using MediatR;
using Tournaments.Contracts.Common;

namespace Tournaments.Application.Features.Matches.RejectPendingReplaySubmission;

public record RejectPendingReplaySubmissionCommand(
    Guid SubmissionId,
    Guid ReviewerUserId,
    string? Reason = null
) : IRequest<ActionMessageDto>;
