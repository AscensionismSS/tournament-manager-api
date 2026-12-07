using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Tournaments.Infrastructure.Persistence;

public class TournamentDbContextFactory : IDesignTimeDbContextFactory<TournamentDbContext>
{
    public TournamentDbContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<TournamentDbContext>();
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__TournamentsDatabase")
            ?? "Host=localhost;Port=5432;Database=TournamentEngineDb;Username=postgres;Password=postgres";

        optionsBuilder.UseNpgsql(
            connectionString,
            npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory_Tournaments"));

        return new TournamentDbContext(optionsBuilder.Options);
    }
}
