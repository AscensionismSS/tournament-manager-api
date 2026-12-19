using MediatR;
using Tournaments.Application.Common.Utilities;
using Tournaments.Application.Features.Players.Services;
using Tournaments.Contracts.Players;
using Tournaments.Domain.Enums;
using Tournaments.Domain.Repositories;

namespace Tournaments.Application.Features.Players.GetPlayerTitles;

public class GetPlayerTitlesHandler : IRequestHandler<GetPlayerTitlesQuery, PlayerTitlesDto>
{
    private readonly ITournamentRepository _tournamentRepository;
    private readonly IDraftSessionRepository _draftSessionRepository;
    private readonly IMatchSeriesRepository _matchSeriesRepository;
    private readonly IPlayerParticipationResolver _participationResolver;
    private readonly ITournamentPlayerAwardRepository? _awardRepository;

    public GetPlayerTitlesHandler(
        ITournamentRepository tournamentRepository,
        IDraftSessionRepository draftSessionRepository,
        IMatchSeriesRepository matchSeriesRepository,
        IPlayerParticipationResolver participationResolver,
        ITournamentPlayerAwardRepository? awardRepository = null)
    {
        _tournamentRepository = tournamentRepository;
        _draftSessionRepository = draftSessionRepository;
        _matchSeriesRepository = matchSeriesRepository;
        _participationResolver = participationResolver;
        _awardRepository = awardRepository;
    }

    public async Task<PlayerTitlesDto> Handle(GetPlayerTitlesQuery request, CancellationToken cancellationToken)
    {
        var extIds = SteamIdConverter.BuildCandidateExternalIds(request.SteamId);
        var draftSessions = await _draftSessionRepository.GetByPlayerAsync(request.PlayerId, extIds, cancellationToken);

        var tournamentIds = draftSessions
            .Select(s => s.TournamentId)
            .Distinct()
            .ToList();

        if (tournamentIds.Count == 0)
        {
            var emptyEditionAwards = await LoadPlayerEditionAwardsAsync(request.PlayerId, extIds, cancellationToken);
            return new PlayerTitlesDto(
                0,
                0,
                0,
                Array.Empty<PlayerTitleEntryDto>(),
                Array.Empty<PlayerTournamentHistoryItemDto>(),
                emptyEditionAwards);
        }

        var tournaments = await _tournamentRepository.GetByIdsAsync(tournamentIds, cancellationToken);
        var allSeries = await _matchSeriesRepository.GetByTournamentIdsAsync(tournamentIds, cancellationToken);

        var participations = _participationResolver.ResolveParticipations(
            request.PlayerId,
            request.SteamId,
            tournaments,
            draftSessions,
            allSeries);

        var titles = new List<PlayerTitleEntryDto>();
        var history = new List<PlayerTournamentHistoryItemDto>();

        foreach (var p in participations)
        {
            var games = _participationResolver.ResolvePlayerGames(
                new[] { p },
                allSeries,
                p.Tournament.Id);

            int gamesPlayed = games.Count;
            int wins = games.Count(g => g.IsWin);
            int losses = gamesPlayed - wins;

            var replayStats = games
                .Where(g => g.Game.ResultSource == ResultSource.ReplayParser && g.Stats is not null)
                .Select(g => g.Stats!)
                .ToList();

            double sumKA = replayStats.Sum(s => s.Kills + s.Assists);
            double sumD = replayStats.Sum(s => s.Deaths);
            double avgKda = replayStats.Count > 0
                ? Math.Round(sumD > 0 ? sumKA / sumD : sumKA, 2)
                : 0;

            if (p.Placement == "Champion")
            {
                titles.Add(new PlayerTitleEntryDto(
                    p.Tournament.Id,
                    p.Tournament.Name,
                    p.Tournament.BannerUrl,
                    p.TeamId,
                    p.TeamName,
                    p.RoleInTeam,
                    p.Tournament.LastUpdatedAtUtc));
            }

            history.Add(new PlayerTournamentHistoryItemDto(
                p.Tournament.Id,
                p.Tournament.Name,
                p.Tournament.BannerUrl,
                p.Tournament.Status.ToString(),
                p.TeamId,
                p.TeamName,
                p.RoleInTeam,
                p.Placement,
                gamesPlayed,
                wins,
                losses,
                avgKda,
                p.Tournament.CreatedAtUtc));
        }

        int runnerUpCount = participations.Count(p => p.Placement == "RunnerUp");
        int top3Count = participations.Count(p => p.Placement == "Top3");
        var editionAwards = await LoadPlayerEditionAwardsAsync(request.PlayerId, extIds, cancellationToken);

        return new PlayerTitlesDto(
            titles.Count,
            runnerUpCount,
            top3Count,
            titles,
            history,
            editionAwards);
    }

    private async Task<IReadOnlyList<PlayerEditionAwardDto>> LoadPlayerEditionAwardsAsync(
        Guid playerId,
        IReadOnlyList<string> extIds,
        CancellationToken cancellationToken)
    {
        if (_awardRepository is null)
        {
            return Array.Empty<PlayerEditionAwardDto>();
        }

        var candidateIds = new List<string>(extIds.Count + 1) { playerId.ToString() };
        candidateIds.AddRange(extIds);

        var awards = await _awardRepository.GetByPlayerAsync(playerId, candidateIds, cancellationToken);
        return awards
            .Select(a => new PlayerEditionAwardDto(
                a.TournamentId,
                a.TournamentName,
                a.TournamentBannerUrl,
                a.TeamId,
                a.TeamName,
                a.AwardCode,
                a.Category,
                a.Title,
                a.Description,
                a.Value,
                a.DisplayValue,
                a.HeroId,
                a.HeroName,
                a.MatchSeriesId,
                a.GameNumber,
                a.AwardedAtUtc))
            .ToList();
    }
}
