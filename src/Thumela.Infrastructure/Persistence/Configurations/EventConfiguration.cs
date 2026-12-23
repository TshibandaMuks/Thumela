using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Thumela.Core.Applications;
using Thumela.Core.Events;

namespace Thumela.Infrastructure.Persistence.Configurations;

internal sealed class EventConfiguration : IEntityTypeConfiguration<WebhookEvent>
{
    public void Configure(EntityTypeBuilder<WebhookEvent> builder)
    {
        builder.ToTable("events");
        builder.HasKey(webhookEvent => webhookEvent.Id);

        builder.Property(webhookEvent => webhookEvent.ApplicationId).IsRequired();
        builder.Property(webhookEvent => webhookEvent.Type).IsRequired().HasMaxLength(200);
        builder.Property(webhookEvent => webhookEvent.IdempotencyKey).HasMaxLength(200);
        builder.Property(webhookEvent => webhookEvent.CreatedAt).IsRequired();

        builder.Property(webhookEvent => webhookEvent.Payload)
            .HasColumnType("jsonb")
            .IsRequired();

        builder.HasOne<Application>()
            .WithMany()
            .HasForeignKey(webhookEvent => webhookEvent.ApplicationId)
            .OnDelete(DeleteBehavior.Restrict);

        // The deliveries are written in the same transaction as the event they belong to, which is
        // what makes "accepted" mean "will be delivered" (FR-6).
        builder.HasMany(webhookEvent => webhookEvent.Deliveries)
            .WithOne()
            .HasForeignKey(delivery => delivery.EventId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Navigation(webhookEvent => webhookEvent.Deliveries).HasField("deliveries");

        // Scoped to the application, so two senders may use the same idempotency key (FR-7).
        builder.HasIndex(webhookEvent => new { webhookEvent.ApplicationId, webhookEvent.IdempotencyKey })
            .IsUnique()
            .HasFilter("idempotency_key is not null");

        builder.HasIndex(webhookEvent => new { webhookEvent.ApplicationId, webhookEvent.CreatedAt });
    }
}
