using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Scraper.Infrastructure.Persistence;

/// <summary>Lets `dotnet ef` create the context without starting a host. Only the provider matters for scaffolding migrations.</summary>
public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        var connection = Environment.GetEnvironmentVariable("ConnectionStrings__Database")
                         ?? "Host=localhost;Database=scraper_design;Username=design;Password=design";
        return new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(connection, npgsql => npgsql.UseVector()).Options);
    }
}
