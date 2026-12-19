using BuildingBlocks.Domain;

namespace Tournaments.Domain.Entities;

/// <summary>
/// Registro imutável de conquista/prêmio individual conquistado em uma edição finalizada de torneio.
/// </summary>
public class TournamentPlayerAward
{
    public Guid Id { get; private set; }
    public Guid TournamentId { get; private set; }
    public string TournamentName { get; private set; } = string.Empty;
    public string? TournamentBannerUrl { get; private set; }
    public Guid TeamId { get; private set; }
    public string TeamName { get; private set; } = string.Empty;
    public Guid DraftPlayerId { get; private set; }
    public string? ExternalUserId { get; private set; }
    public string PlayerName { get; private set; } = string.Empty;
    public string AwardCode { get; private set; } = string.Empty;
    public string Category { get; private set; } = string.Empty;
    public string Title { get; private set; } = string.Empty;
    public string Description { get; private set; } = string.Empty;
    public double Value { get; private set; }
    public string DisplayValue { get; private set; } = string.Empty;
    public int HeroId { get; private set; }
    public string? HeroName { get; private set; }
    public Guid MatchSeriesId { get; private set; }
    public int GameNumber { get; private set; }
    public DateTime AwardedAtUtc { get; private set; }

    private TournamentPlayerAward() { }

    public static TournamentPlayerAward Create(
        Guid tournamentId,
        string tournamentName,
        string? tournamentBannerUrl,
        Guid teamId,
        string teamName,
        Guid draftPlayerId,
        string? externalUserId,
        string playerName,
        string awardCode,
        string category,
        string title,
        string description,
        double value,
        string displayValue,
        int heroId,
        string? heroName,
        Guid matchSeriesId,
        int gameNumber,
        DateTime awardedAtUtc)
    {
        if (tournamentId == Guid.Empty)
            throw new DomainException("TournamentId é obrigatório para registrar prêmio.");
        if (teamId == Guid.Empty)
            throw new DomainException("TeamId é obrigatório para registrar prêmio.");
        if (draftPlayerId == Guid.Empty)
            throw new DomainException("DraftPlayerId é obrigatório para registrar prêmio.");
        if (string.IsNullOrWhiteSpace(awardCode))
            throw new DomainException("AwardCode é obrigatório.");
        if (string.IsNullOrWhiteSpace(title))
            throw new DomainException("Title é obrigatório.");

        return new TournamentPlayerAward
        {
            Id = Guid.NewGuid(),
            TournamentId = tournamentId,
            TournamentName = tournamentName.Trim(),
            TournamentBannerUrl = string.IsNullOrWhiteSpace(tournamentBannerUrl) ? null : tournamentBannerUrl.Trim(),
            TeamId = teamId,
            TeamName = teamName.Trim(),
            DraftPlayerId = draftPlayerId,
            ExternalUserId = string.IsNullOrWhiteSpace(externalUserId) ? null : externalUserId.Trim(),
            PlayerName = string.IsNullOrWhiteSpace(playerName) ? "Jogador" : playerName.Trim(),
            AwardCode = awardCode.Trim(),
            Category = string.IsNullOrWhiteSpace(category) ? "EditionBest" : category.Trim(),
            Title = title.Trim(),
            Description = description.Trim(),
            Value = value,
            DisplayValue = displayValue.Trim(),
            HeroId = heroId,
            HeroName = string.IsNullOrWhiteSpace(heroName) ? null : heroName.Trim(),
            MatchSeriesId = matchSeriesId,
            GameNumber = gameNumber,
            AwardedAtUtc = awardedAtUtc
        };
    }
}
