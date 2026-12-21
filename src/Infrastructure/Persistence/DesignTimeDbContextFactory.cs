using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace CompanyDocs.Infrastructure.Persistence;

/// <summary>Нужна только для `dotnet ef migrations`: к базе не подключается, секретов не содержит.</summary>
public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql("Host=localhost;Database=companydocs_design;Username=design;Password=design")
            .Options;
        return new AppDbContext(options, TimeProvider.System);
    }
}
