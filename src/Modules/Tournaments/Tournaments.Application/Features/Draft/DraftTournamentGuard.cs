using BuildingBlocks.Domain;
using Tournaments.Domain.Enums;
using Tournaments.Domain.Repositories;

namespace Tournaments.Application.Features.Draft;

internal static class DraftTournamentGuard
{
    public static async Task EnsureTournamentAllowsDraftMutationAsync(
        ITournamentRepository? tournamentRepository,
        Guid tournamentId,
        string actionDescription,
        CancellationToken cancellationToken,
        string? registrationOpenErrorMessage = null)
    {
        if (tournamentRepository is null)
            return;

        var tournament = await tournamentRepository.GetByIdAsync(tournamentId, cancellationToken);
        if (tournament is null)
            return;

        if (!string.IsNullOrWhiteSpace(registrationOpenErrorMessage) &&
            tournament.Status == TournamentStatus.RegistrationOpen)
        {
            throw new DomainException(registrationOpenErrorMessage);
        }

        if (tournament.Status == TournamentStatus.Completed || tournament.Status == TournamentStatus.Canceled)
        {
            throw new DomainException($"Não é possível {actionDescription} em um torneio já concluído ou cancelado.");
        }
    }
}
