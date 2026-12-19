using MediatR;
using Tournaments.Application.Features.Players.Services;
using Tournaments.Contracts.Tournaments;
using Tournaments.Domain.Entities;
using Tournaments.Domain.Enums;
using Tournaments.Domain.Repositories;

namespace Tournaments.Application.Features.Tournaments.GetTournamentAwards;

public sealed class GetTournamentAwardsHandler : IRequestHandler<GetTournamentAwardsQuery, TournamentAwardsDto?>
{
    private readonly ITournamentRepository _tournamentRepository;
    private readonly IDraftSessionRepository _draftSessionRepository;
    private readonly IMatchSeriesRepository _matchSeriesRepository;
    private readonly ITournamentPlayerAwardRepository _awardRepository;

    public GetTournamentAwardsHandler(
        ITournamentRepository tournamentRepository,
        IDraftSessionRepository draftSessionRepository,
        IMatchSeriesRepository matchSeriesRepository,
        ITournamentPlayerAwardRepository awardRepository)
    {
        _tournamentRepository = tournamentRepository;
        _draftSessionRepository = draftSessionRepository;
        _matchSeriesRepository = matchSeriesRepository;
        _awardRepository = awardRepository;
    }

    public async Task<TournamentAwardsDto?> Handle(GetTournamentAwardsQuery request, CancellationToken cancellationToken)
    {
        var tournament = await _tournamentRepository.GetByIdAsync(request.TournamentId, cancellationToken);
        if (tournament is null)
            return null;

        if (tournament.Status != TournamentStatus.Completed)
        {
            return new TournamentAwardsDto(
                tournament.Id,
                tournament.Name,
                tournament.BannerUrl,
                tournament.Status.ToString(),
                tournament.EndDateUtc,
                Array.Empty<TournamentPodiumEntryDto>(),
                Array.Empty<TournamentEditionAwardDto>());
        }

        var draftSession = await _draftSessionRepository.GetByTournamentIdAsync(tournament.Id, cancellationToken);
        var seriesList = await _matchSeriesRepository.GetByTournamentIdAsync(tournament.Id, cancellationToken);
        var awards = await _awardRepository.GetByTournamentIdAsync(tournament.Id, cancellationToken);

        var podium = BuildPodium(tournament, draftSession, seriesList);
        var editionRecords = awards
            .Select(a => new TournamentEditionAwardDto(
                a.AwardCode,
                a.Category,
                a.Title,
                a.Description,
                a.TeamId,
                a.TeamName,
                a.DraftPlayerId,
                a.PlayerName,
                a.Value,
                a.DisplayValue,
                a.HeroId,
                a.HeroName,
                a.MatchSeriesId,
                a.GameNumber,
                a.AwardedAtUtc))
            .ToList();

        return new TournamentAwardsDto(
            tournament.Id,
            tournament.Name,
            tournament.BannerUrl,
            tournament.Status.ToString(),
            tournament.EndDateUtc,
            podium,
            editionRecords);
    }

    private static IReadOnlyList<TournamentPodiumEntryDto> BuildPodium(
        Tournament tournament,
        DraftSession? draftSession,
        IReadOnlyList<MatchSeries> seriesList)
    {
        var draftTeamsById = draftSession?.Teams.ToDictionary(t => t.Id)
            ?? new Dictionary<Guid, DraftTeam>();

        var podiumEntries = new List<TournamentPodiumEntryDto>();

        foreach (var team in tournament.Teams)
        {
            var placement = PlayerParticipationResolver.ResolvePlacement(tournament, team.Id, seriesList);
            int? rank = placement switch
            {
                "Champion" => 1,
                "RunnerUp" => 2,
                "Top3" => 3,
                _ => null
            };

            if (!rank.HasValue)
                continue;

            var players = new List<TournamentPodiumPlayerDto>();
            if (draftTeamsById.TryGetValue(team.Id, out var draftTeam))
            {
                foreach (var starter in draftTeam.Starters)
                {
                    players.Add(new TournamentPodiumPlayerDto(
                        starter.Id,
                        starter.Name,
                        draftTeam.CaptainId == starter.Id ? "Captain" : "Starter",
                        starter.AvatarUrl));
                }

                foreach (var reserve in draftTeam.Reserves)
                {
                    players.Add(new TournamentPodiumPlayerDto(
                        reserve.Id,
                        reserve.Name,
                        "Reserve",
                        reserve.AvatarUrl));
                }
            }

            podiumEntries.Add(new TournamentPodiumEntryDto(
                placement,
                rank.Value,
                team.Id,
                team.Name,
                players));
        }

        return podiumEntries
            .OrderBy(p => p.Rank)
            .ThenBy(p => p.TeamName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}
