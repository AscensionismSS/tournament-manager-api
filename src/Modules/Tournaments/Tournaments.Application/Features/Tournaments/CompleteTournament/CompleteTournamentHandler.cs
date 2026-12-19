using BuildingBlocks.Domain;
using MediatR;
using Tournaments.Application.Common.Interfaces;
using Tournaments.Application.Features.Tournaments.Services;
using Tournaments.Contracts.Tournaments;
using Tournaments.Domain.Repositories;

namespace Tournaments.Application.Features.Tournaments.CompleteTournament;

public class CompleteTournamentHandler : IRequestHandler<CompleteTournamentCommand, TournamentStatusUpdatedDto>
{
    private readonly ITournamentRepository _tournamentRepository;
    private readonly ITournamentRealtimeNotifier? _notifier;
    private readonly IPendingReplaySubmissionRepository? _pendingSubmissionRepository;
    private readonly ITournamentAwardsGenerator? _awardsGenerator;

    public CompleteTournamentHandler(
        ITournamentRepository tournamentRepository,
        ITournamentRealtimeNotifier? notifier = null,
        IPendingReplaySubmissionRepository? pendingSubmissionRepository = null,
        ITournamentAwardsGenerator? awardsGenerator = null)
    {
        _tournamentRepository = tournamentRepository;
        _notifier = notifier;
        _pendingSubmissionRepository = pendingSubmissionRepository;
        _awardsGenerator = awardsGenerator;
    }

    public async Task<TournamentStatusUpdatedDto> Handle(CompleteTournamentCommand request, CancellationToken cancellationToken)
    {
        var tournament = await _tournamentRepository.GetByIdAsync(request.TournamentId, cancellationToken)
            ?? throw new DomainException($"Torneio '{request.TournamentId}' não encontrado.");

        if (_pendingSubmissionRepository is not null &&
            await _pendingSubmissionRepository.HasPendingForTournamentAsync(request.TournamentId, cancellationToken))
        {
            throw new DomainException("Existem replays de capitães aguardando aprovação administrativa. Aprove ou recuse todas as pendências antes de finalizar o torneio.");
        }

        tournament.Complete();
        await _tournamentRepository.UpdateAsync(tournament, cancellationToken);

        if (_awardsGenerator is not null)
        {
            await _awardsGenerator.GenerateForCompletedTournamentAsync(tournament, cancellationToken);
        }

        if (_notifier is not null)
        {
            await _notifier.NotifyTournamentWebhookAsync(new TournamentWebhookEventDto(
                tournament.Id,
                tournament.Name,
                "TournamentCompleted",
                $"🏆 O torneio '{tournament.Name}' foi finalizado pelo Admin! Campeão oficial: {tournament.ChampionName ?? "Definido"}.",
                tournament.Version,
                tournament.Status.ToString(),
                null,
                null,
                tournament.ChampionName,
                tournament.LastUpdatedAtUtc), cancellationToken);
        }

        return tournament.ToStatusUpdatedDto();
    }
}
