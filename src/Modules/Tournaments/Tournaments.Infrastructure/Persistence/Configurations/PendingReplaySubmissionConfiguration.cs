using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tournaments.Domain.Entities;

namespace Tournaments.Infrastructure.Persistence.Configurations;

public class PendingReplaySubmissionConfiguration : IEntityTypeConfiguration<PendingReplaySubmission>
{
    public void Configure(EntityTypeBuilder<PendingReplaySubmission> builder)
    {
        builder.ToTable("PendingReplaySubmissions");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.TournamentId).IsRequired();
        builder.Property(x => x.MatchSeriesId).IsRequired();
        builder.Property(x => x.GameNumber).IsRequired();
        builder.Property(x => x.SubmittedByUserId).IsRequired();
        builder.Property(x => x.DotaMatchId).IsRequired();
        builder.Property(x => x.WinnerTeamId).IsRequired();
        builder.Property(x => x.WinnerTeamName).HasMaxLength(200).IsRequired();
        builder.Property(x => x.DurationSeconds).IsRequired();
        builder.Property(x => x.TeamAKills).IsRequired();
        builder.Property(x => x.TeamBKills).IsRequired();
        builder.Property(x => x.PayloadJson).HasColumnType("jsonb").IsRequired();
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(x => x.SubmittedAtUtc).IsRequired();
        builder.Property(x => x.ReviewedByUserId);
        builder.Property(x => x.ReviewedAtUtc);
        builder.Property(x => x.RejectionReason).HasMaxLength(500);

        builder.HasIndex(x => new { x.TournamentId, x.Status });
        builder.HasIndex(x => new { x.MatchSeriesId, x.GameNumber })
            .IsUnique()
            .HasFilter("\"Status\" = 'Pending'");
        builder.HasIndex(x => new { x.TournamentId, x.DotaMatchId })
            .IsUnique()
            .HasFilter("\"Status\" = 'Pending'");
    }
}
