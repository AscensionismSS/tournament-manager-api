using BuildingBlocks.Domain;
using Tournaments.Application.Common.Interfaces;
using Tournaments.Contracts.Tournaments;
using Tournaments.Domain.Entities;
using Tournaments.Domain.Enums;
using Tournaments.Domain.Repositories;
using Tournaments.Domain.ValueObjects;

namespace Tournaments.Application.Common.Services;

public class BracketProgressionService : IBracketProgressionService
{
    private readonly ITournamentRepository _tournamentRepository;
    private readonly IMatchSeriesRepository _matchRepository;
    private readonly ITournamentRealtimeNotifier? _notifier;
    private readonly IUnitOfWork? _unitOfWork;

    public BracketProgressionService(
        ITournamentRepository tournamentRepository,
        IMatchSeriesRepository matchRepository,
        ITournamentRealtimeNotifier? notifier = null,
        IUnitOfWork? unitOfWork = null)
    {
        _tournamentRepository = tournamentRepository;
        _matchRepository = matchRepository;
        _notifier = notifier;
        _unitOfWork = unitOfWork;
    }

    private Task ExecuteAtomicAsync(Func<CancellationToken, Task> operation, CancellationToken ct) =>
        _unitOfWork is not null ? _unitOfWork.ExecuteInTransactionAsync(operation, ct) : operation(ct);

    public async Task ProgressBracketAsync(MatchSeries completedSeries, CancellationToken cancellationToken = default)
    {
        TournamentWebhookEventDto? pendingWebhook = null;

        await ExecuteAtomicAsync(async ct =>
        {
            var tournament = await _tournamentRepository.GetByIdAsync(completedSeries.TournamentId, ct);
            if (tournament == null) return;

            if (completedSeries.Status != MatchSeriesStatus.Completed || !completedSeries.WinnerTeamId.HasValue)
            {
                tournament.Touch();
                await _tournamentRepository.UpdateAsync(tournament, ct);
                var gameMsg = $"Novo mapa registrado em {completedSeries.TeamAName ?? "Time A"} vs {completedSeries.TeamBName ?? "Time B"} ({completedSeries.ScoreTeamA}x{completedSeries.ScoreTeamB}).";
                pendingWebhook = BuildWebhookDto(tournament, "MatchGameRecorded", gameMsg, completedSeries.Id, completedSeries.SlotCode, null);
                return;
            }

            var winnerId = completedSeries.WinnerTeamId.Value;
            var winnerName = (winnerId == completedSeries.TeamAId ? completedSeries.TeamAName : completedSeries.TeamBName) ?? "Vencedor";
            var defeatedName = (winnerId == completedSeries.TeamAId ? completedSeries.TeamBName : completedSeries.TeamAName) ?? "Adversário";

            var currentSlot = tournament.BracketSlots.FirstOrDefault(s => s.Code.Equals(completedSeries.SlotCode, StringComparison.OrdinalIgnoreCase));
            if (currentSlot == null)
            {
                // Partida de fase de grupos não possui progressão topológica de bracket, mas atualiza a versão da tabela
                tournament.Touch();
                await _tournamentRepository.UpdateAsync(tournament, ct);
                var groupMsg = $"Partida de grupo encerrada: {winnerName} venceu {defeatedName} ({completedSeries.ScoreTeamA}x{completedSeries.ScoreTeamB})!";
                pendingWebhook = BuildWebhookDto(tournament, "GroupMatchCompleted", groupMsg, completedSeries.Id, completedSeries.SlotCode, winnerName);
                return;
            }

            // Se for a Grande Final (GF), coroa o campeão mantendo o torneio em Playoffs até finalização manual do Admin
            if (currentSlot.Stage == BracketStage.GrandFinal || currentSlot.Code.Equals("GF", StringComparison.OrdinalIgnoreCase))
            {
                tournament.CrownChampion(winnerId, winnerName);
                await _tournamentRepository.UpdateAsync(tournament, ct);
                var champMsg = $"👑 {winnerName} venceu a Grande Final de '{tournament.Name}'! Aguardando finalização pelo Admin.";
                pendingWebhook = BuildWebhookDto(tournament, "GrandFinalCompleted", champMsg, completedSeries.Id, completedSeries.SlotCode, winnerName);
                return;
            }

            var allMatches = await _matchRepository.GetByTournamentIdAsync(completedSeries.TournamentId, ct);

            // 1. Promove o vencedor para WinnerTargetSlotCode
            if (!string.IsNullOrEmpty(currentSlot.WinnerTargetSlotCode))
            {
                var targetSlot = tournament.BracketSlots.FirstOrDefault(s => s.Code.Equals(currentSlot.WinnerTargetSlotCode, StringComparison.OrdinalIgnoreCase));
                var targetMatch = allMatches.FirstOrDefault(m => m.SlotCode.Equals(currentSlot.WinnerTargetSlotCode, StringComparison.OrdinalIgnoreCase));

                if (targetSlot != null && targetMatch != null)
                {
                    if (targetSlot.TeamASource.Equals($"Winner({currentSlot.Code})", StringComparison.OrdinalIgnoreCase))
                    {
                        targetMatch.AssignTeamA(winnerId, winnerName ?? string.Empty);
                    }
                    else if (targetSlot.TeamBSource.Equals($"Winner({currentSlot.Code})", StringComparison.OrdinalIgnoreCase))
                    {
                        targetMatch.AssignTeamB(winnerId, winnerName ?? string.Empty);
                    }

                    await _matchRepository.UpdateAsync(targetMatch, ct);
                }
            }

            // 2. Desce o perdedor para LoserTargetSlotCode (se houver)
            if (!string.IsNullOrEmpty(currentSlot.LoserTargetSlotCode) && completedSeries.LoserTeamId.HasValue)
            {
                var loserId = completedSeries.LoserTeamId.Value;
                var loserName = loserId == completedSeries.TeamAId ? completedSeries.TeamAName : completedSeries.TeamBName;

                var targetSlot = tournament.BracketSlots.FirstOrDefault(s => s.Code.Equals(currentSlot.LoserTargetSlotCode, StringComparison.OrdinalIgnoreCase));
                var targetMatch = allMatches.FirstOrDefault(m => m.SlotCode.Equals(currentSlot.LoserTargetSlotCode, StringComparison.OrdinalIgnoreCase));

                if (targetSlot != null && targetMatch != null)
                {
                    if (targetSlot.TeamASource.Equals($"Loser({currentSlot.Code})", StringComparison.OrdinalIgnoreCase))
                    {
                        targetMatch.AssignTeamA(loserId, loserName ?? string.Empty);
                    }
                    else if (targetSlot.TeamBSource.Equals($"Loser({currentSlot.Code})", StringComparison.OrdinalIgnoreCase))
                    {
                        targetMatch.AssignTeamB(loserId, loserName ?? string.Empty);
                    }

                    await _matchRepository.UpdateAsync(targetMatch, ct);
                }
            }

            tournament.Touch();
            await _tournamentRepository.UpdateAsync(tournament, ct);
            var bracketMsg = $"Partida {completedSeries.SlotCode} encerrada: {winnerName} venceu {defeatedName} ({completedSeries.ScoreTeamA}x{completedSeries.ScoreTeamB}) e avançou na chave!";
            pendingWebhook = BuildWebhookDto(tournament, "BracketProgressed", bracketMsg, completedSeries.Id, completedSeries.SlotCode, winnerName);
        }, cancellationToken);

        if (pendingWebhook is not null && _notifier is not null)
        {
            await _notifier.NotifyTournamentWebhookAsync(pendingWebhook, cancellationToken);
        }
    }

    public async Task UndoProgressionOnlyAsync(MatchSeries seriesToUndo, CancellationToken cancellationToken = default)
    {
        TournamentWebhookEventDto? pendingWebhook = null;

        await ExecuteAtomicAsync(async ct =>
        {
            pendingWebhook = await UndoProgressionCoreAsync(seriesToUndo, ct);
        }, cancellationToken);

        if (pendingWebhook is not null && _notifier is not null)
        {
            await _notifier.NotifyTournamentWebhookAsync(pendingWebhook, cancellationToken);
        }
    }

    public async Task RollbackBracketProgressionAsync(MatchSeries seriesToRollback, CancellationToken cancellationToken = default)
    {
        TournamentWebhookEventDto? pendingWebhook = null;

        await ExecuteAtomicAsync(async ct =>
        {
            pendingWebhook = await UndoProgressionCoreAsync(seriesToRollback, ct);
            seriesToRollback.RollbackResult();
            await _matchRepository.UpdateAsync(seriesToRollback, ct);
        }, cancellationToken);

        if (pendingWebhook is not null && _notifier is not null)
        {
            await _notifier.NotifyTournamentWebhookAsync(pendingWebhook, cancellationToken);
        }
    }

    private async Task<TournamentWebhookEventDto?> UndoProgressionCoreAsync(MatchSeries seriesToUndo, CancellationToken ct)
    {
        var tournament = await _tournamentRepository.GetByIdAsync(seriesToUndo.TournamentId, ct);
        if (tournament == null) return null;

        var currentSlot = tournament.BracketSlots.FirstOrDefault(s => s.Code.Equals(seriesToUndo.SlotCode, StringComparison.OrdinalIgnoreCase));
        if (currentSlot == null)
        {
            // Partida de grupo: trava de segurança caso os Playoffs já tenham iniciado ou concluído
            if (tournament.Status == TournamentStatus.Playoffs || tournament.Status == TournamentStatus.Completed)
            {
                throw new DomainException($"Não é possível reverter a partida de grupo '{seriesToUndo.SlotCode}' pois a fase de Playoffs já foi iniciada ou concluída. Reverta a fase de Playoffs para a Fase de Grupos primeiro.");
            }

            tournament.Touch();
            await _tournamentRepository.UpdateAsync(tournament, ct);
            return null;
        }

        // Se era a Grande Final e o torneio ainda está em Playoffs com campeão definido, reverte o campeão
        if (currentSlot.Stage == BracketStage.GrandFinal || currentSlot.Code.Equals("GF", StringComparison.OrdinalIgnoreCase))
        {
            if (tournament.Status == TournamentStatus.Playoffs && tournament.ChampionId.HasValue)
            {
                tournament.RevertChampion();
                await _tournamentRepository.UpdateAsync(tournament, ct);
            }
            var gfRevertMsg = $"O resultado da série {seriesToUndo.SlotCode} foi revertido pelo administrador.";
            return BuildWebhookDto(tournament, "MatchReverted", gfRevertMsg, seriesToUndo.Id, seriesToUndo.SlotCode, null);
        }

        var allMatches = await _matchRepository.GetByTournamentIdAsync(seriesToUndo.TournamentId, ct);

        // Validação de segurança: Verifica se as partidas de destino subsequentes já possuem jogos jogados
        MatchSeries? winnerTargetMatch = null;
        BracketSlot? winnerTargetSlot = null;
        if (!string.IsNullOrEmpty(currentSlot.WinnerTargetSlotCode))
        {
            winnerTargetSlot = tournament.BracketSlots.FirstOrDefault(s => s.Code.Equals(currentSlot.WinnerTargetSlotCode, StringComparison.OrdinalIgnoreCase));
            winnerTargetMatch = allMatches.FirstOrDefault(m => m.SlotCode.Equals(currentSlot.WinnerTargetSlotCode, StringComparison.OrdinalIgnoreCase));
            if (winnerTargetMatch != null && winnerTargetMatch.Games.Count > 0)
            {
                throw new DomainException($"Não é possível reverter a partida '{seriesToUndo.SlotCode}' pois a partida subsequente '{winnerTargetMatch.SlotCode}' já possui mapas jogados. Reverta a partida '{winnerTargetMatch.SlotCode}' primeiro.");
            }
        }

        MatchSeries? loserTargetMatch = null;
        BracketSlot? loserTargetSlot = null;
        if (!string.IsNullOrEmpty(currentSlot.LoserTargetSlotCode))
        {
            loserTargetSlot = tournament.BracketSlots.FirstOrDefault(s => s.Code.Equals(currentSlot.LoserTargetSlotCode, StringComparison.OrdinalIgnoreCase));
            loserTargetMatch = allMatches.FirstOrDefault(m => m.SlotCode.Equals(currentSlot.LoserTargetSlotCode, StringComparison.OrdinalIgnoreCase));
            if (loserTargetMatch != null && loserTargetMatch.Games.Count > 0)
            {
                throw new DomainException($"Não é possível reverter a partida '{seriesToUndo.SlotCode}' pois a partida subsequente '{loserTargetMatch.SlotCode}' já possui mapas jogados. Reverta a partida '{loserTargetMatch.SlotCode}' primeiro.");
            }
        }

        // Remove os times promovidos das partidas subsequentes
        if (winnerTargetMatch != null && winnerTargetSlot != null)
        {
            if (winnerTargetSlot.TeamASource.Equals($"Winner({currentSlot.Code})", StringComparison.OrdinalIgnoreCase))
            {
                winnerTargetMatch.ClearTeamA();
            }
            else if (winnerTargetSlot.TeamBSource.Equals($"Winner({currentSlot.Code})", StringComparison.OrdinalIgnoreCase))
            {
                winnerTargetMatch.ClearTeamB();
            }
            await _matchRepository.UpdateAsync(winnerTargetMatch, ct);
        }

        if (loserTargetMatch != null && loserTargetSlot != null)
        {
            if (loserTargetSlot.TeamASource.Equals($"Loser({currentSlot.Code})", StringComparison.OrdinalIgnoreCase))
            {
                loserTargetMatch.ClearTeamA();
            }
            else if (loserTargetSlot.TeamBSource.Equals($"Loser({currentSlot.Code})", StringComparison.OrdinalIgnoreCase))
            {
                loserTargetMatch.ClearTeamB();
            }
            await _matchRepository.UpdateAsync(loserTargetMatch, ct);
        }

        tournament.Touch();
        await _tournamentRepository.UpdateAsync(tournament, ct);
        var revertMsg = $"O resultado da série {seriesToUndo.SlotCode} foi revertido pelo administrador.";
        return BuildWebhookDto(tournament, "MatchReverted", revertMsg, seriesToUndo.Id, seriesToUndo.SlotCode, null);
    }

    private static TournamentWebhookEventDto BuildWebhookDto(
        Tournament tournament,
        string eventType,
        string message,
        Guid? matchSeriesId,
        string? slotCode,
        string? winnerTeamName) =>
        new(
            tournament.Id,
            tournament.Name,
            eventType,
            message,
            tournament.Version,
            tournament.Status.ToString(),
            matchSeriesId,
            slotCode,
            winnerTeamName,
            tournament.LastUpdatedAtUtc);
}
