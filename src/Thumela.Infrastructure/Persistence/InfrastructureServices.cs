using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Thumela.Infrastructure.Persistence;

public static class InfrastructureServices
{
    public static IServiceCollection AddThumelaPersistence(
        this IServiceCollection services,
        string connectionString)
    {
        // One data source for the whole process: it owns the connection pool, and the health check
        // uses it directly rather than going through EF.
        services.AddSingleton(_ => NpgsqlDataSource.Create(connectionString));

        services.AddDbContext<ThumelaDbContext>((provider, options) => options
            .UseNpgsql(provider.GetRequiredService<NpgsqlDataSource>())
            .UseSnakeCaseNamingConvention());

        return services;
    }
}
