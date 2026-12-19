using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tournaments.Domain.Entities;

namespace Tournaments.Infrastructure.Persistence.Configurations;

public class TournamentPlayerAwardConfiguration : IEntityTypeConfiguration<TournamentPlayerAward>
{
    public void Configure(EntityTypeBuilder<TournamentPlayerAward> builder)
    {
        builder.ToTable("TournamentPlayerAwards");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.TournamentId).IsRequired();
        builder.Property(x => x.TournamentName).HasMaxLength(200).IsRequired();
        builder.Property(x => x.TournamentBannerUrl).HasMaxLength(1000);
        builder.Property(x => x.TeamId).IsRequired();
        builder.Property(x => x.TeamName).HasMaxLength(200).IsRequired();
        builder.Property(x => x.DraftPlayerId).IsRequired();
        builder.Property(x => x.ExternalUserId).HasMaxLength(100);
        builder.Property(x => x.PlayerName).HasMaxLength(200).IsRequired();
        builder.Property(x => x.AwardCode).HasMaxLength(64).IsRequired();
        builder.Property(x => x.Category).HasMaxLength(64).IsRequired();
        builder.Property(x => x.Title).HasMaxLength(150).IsRequired();
        builder.Property(x => x.Description).HasMaxLength(400).IsRequired();
        builder.Property(x => x.Value).IsRequired();
        builder.Property(x => x.DisplayValue).HasMaxLength(64).IsRequired();
        builder.Property(x => x.HeroId).IsRequired();
        builder.Property(x => x.HeroName).HasMaxLength(100);
        builder.Property(x => x.MatchSeriesId).IsRequired();
        builder.Property(x => x.GameNumber).IsRequired();
        builder.Property(x => x.AwardedAtUtc).IsRequired();

        builder.HasIndex(x => x.TournamentId);
        builder.HasIndex(x => x.DraftPlayerId);
        builder.HasIndex(x => x.ExternalUserId);
        builder.HasIndex(x => new { x.TournamentId, x.AwardCode }).IsUnique();
    }
}
