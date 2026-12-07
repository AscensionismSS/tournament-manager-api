using Identity.Domain.Entities;
using Identity.Domain.Enums;
using Identity.Domain.Repositories;
using Identity.Infrastructure.Persistence;
using Identity.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Identity.Infrastructure.Repositories;

public class EfAccountRecoveryRepository : IAccountRecoveryRepository
{
    private readonly IdentityDbContext _context;

    public EfAccountRecoveryRepository(
        IdentityDbContext context,
        IOptions<JwtOptions>? jwtOptions = null)
    {
        _context = context;
        var secret = jwtOptions?.Value.SecretKey;
        if (string.IsNullOrWhiteSpace(secret))
        {
            throw new InvalidOperationException(
                "Segurança Crítica: 'Jwt:SecretKey' é obrigatório para proteção dos tokens de recuperação de conta.");
        }
    }

    public async Task<AccountRecoveryToken?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await _context.RecoveryTokens
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == id, ct);
    }

    public async Task<AccountRecoveryToken?> GetByTokenAsync(string token, CancellationToken ct = default)
    {
        var normalized = token.Trim().ToLowerInvariant();
        var lookupPrefix = $"v1:{TokenProtectionHelper.ComputeLookupHash(normalized)}:";

        return await _context.RecoveryTokens
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.Token.StartsWith(lookupPrefix), ct);
    }

    public async Task<IReadOnlyList<AccountRecoveryToken>> GetAllAsync(CancellationToken ct = default)
    {
        return await _context.RecoveryTokens
            .AsNoTracking()
            .ToListAsync(ct);
    }

    public async Task AddAsync(AccountRecoveryToken token, CancellationToken ct = default)
    {
        await _context.RecoveryTokens.AddAsync(token, ct);
        await _context.SaveChangesAsync(ct);
    }

    public async Task UpdateAsync(AccountRecoveryToken token, CancellationToken ct = default)
    {
        _context.RecoveryTokens.Update(token);
        await _context.SaveChangesAsync(ct);
    }

    public async Task<bool> HasActiveTokenAsync(Guid userId, RecoveryTokenType type, CancellationToken ct = default)
    {
        var utcNow = DateTime.UtcNow;
        return await _context.RecoveryTokens
            .AsNoTracking()
            .AnyAsync(t => t.UserId == userId && t.Type == type && !t.IsUsed && t.ExpiresAtUtc > utcNow, ct);
    }

    public async Task InvalidateActiveTokensAsync(Guid userId, RecoveryTokenType type, CancellationToken ct = default)
    {
        var utcNow = DateTime.UtcNow;
        var activeTokens = await _context.RecoveryTokens
            .Where(t => t.UserId == userId && t.Type == type && !t.IsUsed && t.ExpiresAtUtc > utcNow)
            .ToListAsync(ct);

        if (activeTokens.Count == 0)
        {
            return;
        }

        foreach (var item in activeTokens)
        {
            item.Reject(utcNow);
        }

        await _context.SaveChangesAsync(ct);
    }
}
