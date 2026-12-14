using MediatR;
using Tournaments.Contracts.Matches;
using Tournaments.Domain.Enums;

namespace Tournaments.Application.Features.Matches.GetPendingReplaySubmissions;

public record GetPendingReplaySubmissionsQuery(
    Guid? TournamentId = null,
    PendingSubmissionStatus? Status = PendingSubmissionStatus.Pending
) : IRequest<IReadOnlyList<PendingReplaySubmissionDto>>;
