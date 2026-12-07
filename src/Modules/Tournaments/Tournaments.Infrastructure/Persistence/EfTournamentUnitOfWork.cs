using Microsoft.EntityFrameworkCore;
using Tournaments.Application.Common.Interfaces;

namespace Tournaments.Infrastructure.Persistence;

public class EfTournamentUnitOfWork : IUnitOfWork
{
    private readonly TournamentDbContext _dbContext;

    public EfTournamentUnitOfWork(TournamentDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task ExecuteInTransactionAsync(
        Func<CancellationToken, Task> operation,
        CancellationToken cancellationToken = default)
    {
        if (_dbContext.Database.CurrentTransaction is not null)
        {
            await operation(cancellationToken);
            return;
        }

        var strategy = _dbContext.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async ct =>
        {
            await using var transaction = await _dbContext.Database.BeginTransactionAsync(ct);
            await operation(ct);
            await transaction.CommitAsync(ct);
        }, cancellationToken);
    }
}
