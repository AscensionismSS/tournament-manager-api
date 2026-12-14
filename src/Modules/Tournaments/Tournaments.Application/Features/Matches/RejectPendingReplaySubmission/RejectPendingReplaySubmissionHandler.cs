using BuildingBlocks.Domain;
using MediatR;
using Tournaments.Contracts.Common;
using Tournaments.Domain.Repositories;

namespace Tournaments.Application.Features.Matches.RejectPendingReplaySubmission;

public class RejectPendingReplaySubmissionHandler : IRequestHandler<RejectPendingReplaySubmissionCommand, ActionMessageDto>
{
    private readonly IPendingReplaySubmissionRepository _pendingRepository;

    public RejectPendingReplaySubmissionHandler(IPendingReplaySubmissionRepository pendingRepository)
    {
        _pendingRepository = pendingRepository;
    }

    public async Task<ActionMessageDto> Handle(RejectPendingReplaySubmissionCommand request, CancellationToken cancellationToken)
    {
        var submission = await _pendingRepository.GetByIdAsync(request.SubmissionId, cancellationToken)
            ?? throw new DomainException($"Submissão pendente '{request.SubmissionId}' não encontrada.");

        submission.Reject(request.ReviewerUserId, request.Reason);
        await _pendingRepository.UpdateAsync(submission, cancellationToken);

        return new ActionMessageDto(
            $"Submissão do Jogo #{submission.GameNumber} (Partida #{submission.DotaMatchId}) recusada. O envio foi liberado novamente.");
    }
}
