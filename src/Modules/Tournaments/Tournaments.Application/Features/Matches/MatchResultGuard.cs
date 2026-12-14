using BuildingBlocks.Domain;
using Tournaments.Application.Common.Interfaces;
using Tournaments.Domain.Entities;
using Tournaments.Domain.Enums;
using Tournaments.Domain.Repositories;

namespace Tournaments.Application.Features.Matches;

internal static class MatchResultGuard
{
    public static void EnsureTournamentAllowsResultModification(Tournament? tournament)
    {
        if (tournament is null)
            return;

        if (tournament.IsResultSubmissionLocked)
        {
            throw new DomainException($"O envio e alteração de resultados para este campeonato está bloqueado pela administração. Motivo: {tournament.ResultLockReason ?? "Não informado"}.");
        }

        if (tournament.Status == TournamentStatus.Canceled)
        {
            throw new DomainException("Não é possível registrar ou alterar resultados em um campeonato cancelado.");
        }

        if (tournament.Status == TournamentStatus.Completed)
        {
            throw new DomainException("Não é possível registrar ou alterar resultados em um campeonato já concluído.");
        }
    }

    public static void EnsureSeriesAndTournamentReadyForResult(
        MatchSeries series,
        Tournament? tournament,
        string? pendingSeriesMessage = null)
    {
        if (series.Status == MatchSeriesStatus.Pending || !series.TeamAId.HasValue || !series.TeamBId.HasValue)
        {
            throw new DomainException(pendingSeriesMessage
                ?? "Não é possível registrar resultado em uma partida cujas equipes ainda não foram definidas pelos confrontos anteriores.");
        }

        EnsureTournamentAllowsResultModification(tournament);

        if (tournament is not null && tournament.Status == TournamentStatus.RegistrationOpen)
        {
            throw new DomainException("Não é possível registrar resultados em um campeonato que ainda não foi iniciado.");
        }
    }

    public static MatchGame? ResolveExistingOrValidateNewGame(MatchSeries series, int? gameNumber)
    {
        var existingGame = gameNumber.HasValue
            ? series.Games.FirstOrDefault(g => g.GameNumber == gameNumber.Value)
            : null;

        if (existingGame is null)
        {
            if (gameNumber.HasValue)
            {
                if (gameNumber.Value <= 0)
                {
                    throw new DomainException("O número do jogo deve ser maior que zero.");
                }

                if (gameNumber.Value > series.Games.Count + 1)
                {
                    throw new DomainException($"Não é possível registrar o Jogo #{gameNumber.Value} antes de registrar o Jogo #{gameNumber.Value - 1}.");
                }

                if (gameNumber.Value != series.Games.Count + 1)
                {
                    throw new DomainException($"Jogo número {gameNumber.Value} não encontrado na série.");
                }
            }

            if (series.Status == MatchSeriesStatus.Completed)
            {
                throw new DomainException($"A série #{series.Id} já foi finalizada ({series.ScoreTeamA} x {series.ScoreTeamB}). Não é possível adicionar novos jogos.");
            }
        }

        return existingGame;
    }

    public static Task ExecuteAtomicAsync(
        IUnitOfWork? unitOfWork,
        Func<CancellationToken, Task> operation,
        CancellationToken ct)
        => unitOfWork is not null ? unitOfWork.ExecuteInTransactionAsync(operation, ct) : operation(ct);

    public static async Task SupersedePendingForGameAsync(
        IPendingReplaySubmissionRepository? pendingRepository,
        Guid matchSeriesId,
        int gameNumber,
        string reason,
        CancellationToken ct)
    {
        if (pendingRepository is null)
            return;

        var pending = await pendingRepository.GetPendingBySeriesAndGameAsync(matchSeriesId, gameNumber, ct);
        if (pending is not null)
        {
            pending.SupersedeByAdmin(reason);
            await pendingRepository.UpdateAsync(pending, ct);
        }
    }

    public static async Task SupersedeAllPendingForSeriesAsync(
        IPendingReplaySubmissionRepository? pendingRepository,
        Guid tournamentId,
        Guid matchSeriesId,
        string reason,
        CancellationToken ct)
    {
        if (pendingRepository is null)
            return;

        var pendings = await pendingRepository.GetPendingByTournamentIdAsync(tournamentId, ct);
        foreach (var pending in pendings.Where(p => p.MatchSeriesId == matchSeriesId))
        {
            var tracked = await pendingRepository.GetByIdAsync(pending.Id, ct);
            if (tracked is not null)
            {
                tracked.SupersedeByAdmin(reason);
                await pendingRepository.UpdateAsync(tracked, ct);
            }
        }
    }
}
