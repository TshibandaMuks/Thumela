using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Thumela.Infrastructure.Persistence;

/// <summary>
/// Used only by the EF Core command-line tools, which need to build the model without starting the
/// application. The connection string is never opened, so a placeholder is enough.
/// </summary>
internal sealed class ThumelaDbContextFactory : IDesignTimeDbContextFactory<ThumelaDbContext>
{
    public ThumelaDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<ThumelaDbContext>()
            .UseNpgsql("Host=localhost;Database=thumela;Username=thumela;Password=thumela")
            .UseSnakeCaseNamingConvention()
            .Options;

        return new ThumelaDbContext(options);
    }
}
