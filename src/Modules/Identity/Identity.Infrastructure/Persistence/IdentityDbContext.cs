using Identity.Domain.Entities;
using Identity.Infrastructure.Persistence.Configurations;
using Identity.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Identity.Infrastructure.Persistence;

public class IdentityDbContext : DbContext
{
    private readonly byte[]? _recoveryTokenEncryptionKey;

    public DbSet<User> Users => Set<User>();
    public DbSet<Invitation> Invitations => Set<Invitation>();
    public DbSet<AccountRecoveryToken> RecoveryTokens => Set<AccountRecoveryToken>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    public IdentityDbContext(
        DbContextOptions<IdentityDbContext> options,
        IOptions<JwtOptions>? jwtOptions = null) : base(options)
    {
        var secret = jwtOptions?.Value.SecretKey;
        if (!string.IsNullOrWhiteSpace(secret))
        {
            _recoveryTokenEncryptionKey = TokenProtectionHelper.DeriveKey(secret);
        }
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(
            typeof(IdentityDbContext).Assembly,
            t => t != typeof(AccountRecoveryTokenConfiguration));
        modelBuilder.ApplyConfiguration(new AccountRecoveryTokenConfiguration(_recoveryTokenEncryptionKey));
    }
}
