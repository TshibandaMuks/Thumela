using Microsoft.EntityFrameworkCore;
using Thumela.Core.Applications;
using Thumela.Core.Deliveries;
using Thumela.Core.Endpoints;
using Thumela.Core.Events;

namespace Thumela.Infrastructure.Persistence;

public sealed class ThumelaDbContext(DbContextOptions<ThumelaDbContext> options) : DbContext(options)
{
    public DbSet<Application> Applications => Set<Application>();

    public DbSet<WebhookEndpoint> Endpoints => Set<WebhookEndpoint>();

    public DbSet<WebhookEvent> Events => Set<WebhookEvent>();

    public DbSet<Delivery> Deliveries => Set<Delivery>();

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ThumelaDbContext).Assembly);
}
