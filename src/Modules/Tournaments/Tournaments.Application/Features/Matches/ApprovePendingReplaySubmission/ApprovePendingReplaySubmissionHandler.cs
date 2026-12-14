using System.Text.Json;
using BuildingBlocks.Domain;
using MediatR;
using Tournaments.Application.Common.Interfaces;
using Tournaments.Application.Features.Matches.RecordReplayResult;
using Tournaments.Contracts.Common;
using Tournaments.Contracts.Replay;
using Tournaments.Domain.Repositories;

namespace Tournaments.Application.Features.Matches.ApprovePendingReplaySubmission;

public class ApprovePendingReplaySubmissionHandler : IRequestHandler<ApprovePendingReplaySubmissionCommand, ActionMessageDto>
{
    private readonly IPendingReplaySubmissionRepository _pendingRepository;
    private readonly IMatchSeriesRepository _matchRepository;
    private readonly ITournamentRepository _tournamentRepository;
    private readonly ISender _sender;
    private readonly IUnitOfWork? _unitOfWork;

    public ApprovePendingReplaySubmissionHandler(
        IPendingReplaySubmissionRepository pendingRepository,
        IMatchSeriesRepository matchRepository,
        ITournamentRepository tournamentRepository,
        ISender sender,
        IUnitOfWork? unitOfWork = null)
    {
        _pendingRepository = pendingRepository;
        _matchRepository = matchRepository;
        _tournamentRepository = tournamentRepository;
        _sender = sender;
        _unitOfWork = unitOfWork;
    }

    public async Task<ActionMessageDto> Handle(ApprovePendingReplaySubmissionCommand request, CancellationToken cancellationToken)
    {
        var submission = await _pendingRepository.GetByIdAsync(request.SubmissionId, cancellationToken)
            ?? throw new DomainException($"Submissão pendente '{request.SubmissionId}' não encontrada.");

        var series = await _matchRepository.GetByIdAsync(submission.MatchSeriesId, cancellationToken)
            ?? throw new DomainException($"Série de partida '{submission.MatchSeriesId}' não encontrada.");

        var tournament = await _tournamentRepository.GetByIdAsync(submission.TournamentId, cancellationToken);
        MatchResultGuard.EnsureSeriesAndTournamentReadyForResult(series, tournament);

        if (series.Status == Domain.Enums.MatchSeriesStatus.Completed ||
            series.Games.Any(g => g.GameNumber == submission.GameNumber))
        {
            throw new DomainException(
                $"O Jogo #{submission.GameNumber} ou a série já possui um resultado oficial registrado. Recuse esta submissão pendente.");
        }

        var ingestionDto = JsonSerializer.Deserialize<MatchResultIngestionDto>(submission.PayloadJson)
            ?? throw new DomainException("Não foi possível desserializar os dados do replay pendente.");

        await MatchResultGuard.ExecuteAtomicAsync(_unitOfWork, async ct =>
        {
            submission.Approve(request.ReviewerUserId);
            await _pendingRepository.UpdateAsync(submission, ct);
            await _sender.Send(new RecordReplayResultCommand(ingestionDto), ct);
        }, cancellationToken);

        return new ActionMessageDto(
            $"Resultado do Jogo #{submission.GameNumber} (Partida #{submission.DotaMatchId}) aprovado e contabilizado com sucesso.");
    }
}
