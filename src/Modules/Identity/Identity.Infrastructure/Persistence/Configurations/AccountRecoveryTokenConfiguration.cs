using Identity.Domain.Entities;
using Identity.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Identity.Infrastructure.Persistence.Configurations;

public class AccountRecoveryTokenConfiguration : IEntityTypeConfiguration<AccountRecoveryToken>
{
    private readonly byte[]? _encryptionKey;

    public AccountRecoveryTokenConfiguration() : this(null)
    {
    }

    public AccountRecoveryTokenConfiguration(byte[]? encryptionKey)
    {
        _encryptionKey = encryptionKey;
    }

    public void Configure(EntityTypeBuilder<AccountRecoveryToken> builder)
    {
        builder.ToTable("AccountRecoveryTokens");

        builder.HasKey(t => t.Id);

        builder.Property(t => t.UserId)
            .IsRequired();

        builder.Property(t => t.Email)
            .IsRequired()
            .HasMaxLength(256);

        var tokenProperty = builder.Property(t => t.Token)
            .IsRequired()
            .HasMaxLength(512);

        if (_encryptionKey is not null)
        {
            var key = _encryptionKey;
            tokenProperty.HasConversion(
                v => TokenProtectionHelper.Protect(v, key),
                v => TokenProtectionHelper.Unprotect(v, key));
        }

        builder.HasIndex(t => t.Token)
            .IsUnique();

        builder.Property(t => t.Type)
            .IsRequired();

        builder.Property(t => t.CreatedAtUtc)
            .IsRequired();

        builder.Property(t => t.ExpiresAtUtc)
            .IsRequired();

        builder.Property(t => t.IsUsed)
            .IsRequired();

        builder.Property(t => t.UsedAtUtc)
            .IsRequired(false);
    }
}
