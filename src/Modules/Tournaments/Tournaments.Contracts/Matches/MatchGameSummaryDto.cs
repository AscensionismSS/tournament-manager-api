namespace Tournaments.Contracts.Matches;

/// <summary>
/// Contrato enxuto (Context-Specific DTO) para exibição de mapas na listagem de partidas do torneio.
/// Envia apenas os HeroIds de cada equipe em vez do payload completo de PlayerStats (itens, dano, wards, etc.).
/// </summary>
public record MatchGameSummaryDto(
    Guid Id,
    int GameNumber,
    string ResultSource,
    Guid WinnerTeamId,
    long DurationSeconds,
    int TeamAKills,
    int TeamBKills,
    bool IsWalkover,
    long? DotaMatchId,
    Guid? FirstPickTeamId = null,
    IReadOnlyList<int>? TeamABanHeroIds = null,
    IReadOnlyList<int>? TeamBBanHeroIds = null,
    IReadOnlyList<int>? TeamAHeroIds = null,
    IReadOnlyList<int>? TeamBHeroIds = null,
    int TeamARoshanKills = 0,
    int TeamBRoshanKills = 0,
    int TeamAAegisStolen = 0,
    int TeamBAegisStolen = 0
);
