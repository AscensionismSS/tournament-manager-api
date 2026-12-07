using MediatR;
using Tournaments.Contracts.Matches;

namespace Tournaments.Application.Features.Matches.UploadMatchReplay;

public record UploadMatchReplayCommand(
    Guid MatchSeriesId,
    Stream ReplayStream,
    string FileName,
    Guid? RequestUserId = null,
    int? GameNumber = null,
    bool IsAdmin = true
) : IRequest<UploadMatchReplayResult>;
