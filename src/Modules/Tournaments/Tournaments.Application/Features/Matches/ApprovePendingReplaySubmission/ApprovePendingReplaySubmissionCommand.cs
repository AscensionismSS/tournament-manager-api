using MediatR;
using Tournaments.Contracts.Common;

namespace Tournaments.Application.Features.Matches.ApprovePendingReplaySubmission;

public record ApprovePendingReplaySubmissionCommand(
    Guid SubmissionId,
    Guid ReviewerUserId
) : IRequest<ActionMessageDto>;
