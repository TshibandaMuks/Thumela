using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Thumela.Core.Deliveries;

namespace Thumela.Infrastructure.Persistence.Configurations;

internal sealed class DeliveryConfiguration : IEntityTypeConfiguration<Delivery>
{
    public void Configure(EntityTypeBuilder<Delivery> builder)
    {
        builder.ToTable("deliveries");
        builder.HasKey(delivery => delivery.Id);

        builder.Property(delivery => delivery.EventId).IsRequired();
        builder.Property(delivery => delivery.EndpointId).IsRequired();
        builder.Property(delivery => delivery.AttemptCount).IsRequired();
        builder.Property(delivery => delivery.NextAttemptAt).IsRequired();
        builder.Property(delivery => delivery.CreatedAt).IsRequired();

        // Stored as lowercase text rather than an integer so that the queue queries an operator
        // runs by hand read the way the PRD writes them: status = 'pending'.
        builder.Property(delivery => delivery.Status)
            .HasConversion(
                status => status.ToString().ToLowerInvariant(),
                value => Enum.Parse<DeliveryStatus>(value, ignoreCase: true))
            .HasMaxLength(20)
            .IsRequired();

        builder.HasOne<Thumela.Core.Endpoints.WebhookEndpoint>()
            .WithMany()
            .HasForeignKey(delivery => delivery.EndpointId)
            .OnDelete(DeleteBehavior.Restrict);

        // One delivery per event per endpoint — except for replays, which are deliberately extra
        // rows carrying the same event and endpoint (FR-18).
        builder.HasIndex(delivery => new { delivery.EventId, delivery.EndpointId })
            .IsUnique()
            .HasFilter("replay_of is null");

        // The queue index. Partial on pending rows only, so it stays small as succeeded and dead
        // history accumulates behind it.
        builder.HasIndex(delivery => delivery.NextAttemptAt)
            .HasDatabaseName("ix_deliveries_due")
            .HasFilter("status = 'pending'");
    }
}
