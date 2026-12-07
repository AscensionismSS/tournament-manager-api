using MediatR;
using Tournaments.Application.Common.Utilities;
using Tournaments.Application.Features.Players.Services;
using Tournaments.Contracts.Players;
using Tournaments.Domain.Repositories;

namespace Tournaments.Application.Features.Players.GetPlayerStats;

public class GetPlayerStatsHandler : IRequestHandler<GetPlayerStatsQuery, PlayerStatsDto>
{
    private readonly ITournamentRepository _tournamentRepository;
    private readonly IDraftSessionRepository _draftSessionRepository;
    private readonly IMatchSeriesRepository _matchSeriesRepository;
    private readonly IPlayerParticipationResolver _participationResolver;
    private readonly IPlayerStatsAggregator _aggregator;

    public GetPlayerStatsHandler(
        ITournamentRepository tournamentRepository,
        IDraftSessionRepository draftSessionRepository,
        IMatchSeriesRepository matchSeriesRepository,
        IPlayerParticipationResolver participationResolver,
        IPlayerStatsAggregator aggregator)
    {
        _tournamentRepository = tournamentRepository;
        _draftSessionRepository = draftSessionRepository;
        _matchSeriesRepository = matchSeriesRepository;
        _participationResolver = participationResolver;
        _aggregator = aggregator;
    }

    public async Task<PlayerStatsDto> Handle(GetPlayerStatsQuery request, CancellationToken cancellationToken)
    {
        var extIds = SteamIdConverter.BuildCandidateExternalIds(request.Profile.SteamId);
        var draftSessions = await _draftSessionRepository.GetByPlayerAsync(request.PlayerId, extIds, cancellationToken);

        var tournamentIds = draftSessions
            .Select(s => s.TournamentId)
            .Distinct()
            .ToList();

        if (tournamentIds.Count == 0)
        {
            return new PlayerStatsDto(
                request.Profile,
                request.TournamentId,
                _aggregator.AggregateSummary(Array.Empty<PlayerGameEntry>(), Array.Empty<PlayerTournamentParticipation>()),
                Array.Empty<PlayerHeroPoolItemDto>(),
                _aggregator.AggregatePersonalRecords(Array.Empty<PlayerGameEntry>()),
                Array.Empty<PlayerTournamentOptionDto>());
        }

        var tournaments = await _tournamentRepository.GetByIdsAsync(tournamentIds, cancellationToken);
        var allSeries = await _matchSeriesRepository.GetByTournamentIdsAsync(tournamentIds, cancellationToken);

        var allParticipations = _participationResolver.ResolveParticipations(
            request.PlayerId,
            request.Profile.SteamId,
            tournaments,
            draftSessions,
            allSeries);

        var availableTournaments = allParticipations
            .GroupBy(p => p.Tournament.Id)
            .Select(g => new PlayerTournamentOptionDto(g.Key, g.First().Tournament.Name))
            .ToList();

        var filteredParticipations = request.TournamentId.HasValue
            ? allParticipations.Where(p => p.Tournament.Id == request.TournamentId.Value).ToList()
            : allParticipations;

        var games = _participationResolver.ResolvePlayerGames(
            allParticipations,
            allSeries,
            request.TournamentId);

        var summary = _aggregator.AggregateSummary(games, filteredParticipations);
        var heroPool = _aggregator.AggregateHeroPool(games);
        var personalRecords = _aggregator.AggregatePersonalRecords(games);

        return new PlayerStatsDto(
            request.Profile,
            request.TournamentId,
            summary,
            heroPool,
            personalRecords,
            availableTournaments);
    }
}
