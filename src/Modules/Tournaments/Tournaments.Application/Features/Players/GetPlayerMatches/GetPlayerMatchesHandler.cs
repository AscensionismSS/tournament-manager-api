using MediatR;
using Tournaments.Application.Common.Utilities;
using Tournaments.Application.Features.Players.Services;
using Tournaments.Contracts.Players;
using Tournaments.Domain.Enums;
using Tournaments.Domain.Repositories;

namespace Tournaments.Application.Features.Players.GetPlayerMatches;

public class GetPlayerMatchesHandler : IRequestHandler<GetPlayerMatchesQuery, PlayerMatchesPageDto>
{
    private readonly ITournamentRepository _tournamentRepository;
    private readonly IDraftSessionRepository _draftSessionRepository;
    private readonly IMatchSeriesRepository _matchSeriesRepository;
    private readonly IPlayerParticipationResolver _participationResolver;

    public GetPlayerMatchesHandler(
        ITournamentRepository tournamentRepository,
        IDraftSessionRepository draftSessionRepository,
        IMatchSeriesRepository matchSeriesRepository,
        IPlayerParticipationResolver participationResolver)
    {
        _tournamentRepository = tournamentRepository;
        _draftSessionRepository = draftSessionRepository;
        _matchSeriesRepository = matchSeriesRepository;
        _participationResolver = participationResolver;
    }

    public async Task<PlayerMatchesPageDto> Handle(GetPlayerMatchesQuery request, CancellationToken cancellationToken)
    {
        int pageSize = Math.Clamp(request.PageSize, 1, 50);
        int page = Math.Max(1, request.Page);

        var extIds = SteamIdConverter.BuildCandidateExternalIds(request.SteamId);
        var draftSessions = await _draftSessionRepository.GetByPlayerAsync(request.PlayerId, extIds, cancellationToken);

        var tournamentIds = draftSessions
            .Select(s => s.TournamentId)
            .Distinct()
            .ToList();

        if (request.TournamentId.HasValue)
        {
            tournamentIds = tournamentIds.Contains(request.TournamentId.Value)
                ? [request.TournamentId.Value]
                : [];
        }

        if (tournamentIds.Count == 0)
        {
            return new PlayerMatchesPageDto(page, pageSize, 0, 0, Array.Empty<PlayerMatchHistoryItemDto>());
        }

        var tournaments = await _tournamentRepository.GetByIdsAsync(tournamentIds, cancellationToken);
        var allSeries = await _matchSeriesRepository.GetByTournamentIdsAsync(tournamentIds, cancellationToken);

        var participations = _participationResolver.ResolveParticipations(
            request.PlayerId,
            request.SteamId,
            tournaments,
            draftSessions,
            allSeries);

        IEnumerable<PlayerGameEntry> query = _participationResolver.ResolvePlayerGames(
            participations,
            allSeries,
            request.TournamentId);

        if (!request.IncludeWalkovers)
        {
            query = query.Where(g => !g.Game.IsWalkover);
        }

        if (!request.IncludeManual)
        {
            query = query.Where(g => !(g.Game.ResultSource == ResultSource.Manual && !g.Game.IsWalkover));
        }

        if (request.HeroId.HasValue && request.HeroId.Value > 0)
        {
            query = query.Where(g => g.Stats is not null && g.Stats.HeroId == request.HeroId.Value);
        }

        if (!string.IsNullOrWhiteSpace(request.Result))
        {
            var r = request.Result.Trim();
            if (r.Equals("Win", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(g => g.IsWin);
            }
            else if (r.Equals("Loss", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(g => !g.IsWin);
            }
        }

        var filtered = query.ToList();

        int totalCount = filtered.Count;
        int totalPages = totalCount == 0 ? 0 : (int)Math.Ceiling(totalCount / (double)pageSize);

        var items = filtered
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(g => new PlayerMatchHistoryItemDto(
                g.Series.Id,
                g.Tournament.Id,
                g.Tournament.Name,
                g.Game.GameNumber,
                g.Game.DotaMatchId,
                g.TeamId,
                g.TeamName,
                g.IsWin,
                g.Game.ResultSource.ToString(),
                g.Game.IsWalkover,
                g.Game.DurationSeconds,
                g.Stats?.HeroId,
                g.Stats?.HeroName,
                g.Stats?.Kills,
                g.Stats?.Deaths,
                g.Stats?.Assists,
                g.Tournament.BannerUrl))
            .ToList();

        return new PlayerMatchesPageDto(
            page,
            pageSize,
            totalCount,
            totalPages,
            items);
    }
}
