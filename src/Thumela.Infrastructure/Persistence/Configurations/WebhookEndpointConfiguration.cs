using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Thumela.Core.Applications;
using Thumela.Core.Endpoints;

namespace Thumela.Infrastructure.Persistence.Configurations;

internal sealed class WebhookEndpointConfiguration : IEntityTypeConfiguration<WebhookEndpoint>
{
    public void Configure(EntityTypeBuilder<WebhookEndpoint> builder)
    {
        builder.ToTable("endpoints");
        builder.HasKey(endpoint => endpoint.Id);

        builder.Property(endpoint => endpoint.ApplicationId).IsRequired();
        builder.Property(endpoint => endpoint.Url).IsRequired().HasMaxLength(2048);
        builder.Property(endpoint => endpoint.Description).HasMaxLength(500);
        builder.Property(endpoint => endpoint.IsEnabled).IsRequired();
        builder.Property(endpoint => endpoint.CreatedAt).IsRequired();

        // text[] rather than a join table: the list is short, always read whole, and PostgreSQL can
        // index and filter it directly.
        builder.Property(endpoint => endpoint.EventTypes)
            .HasColumnType("text[]")
            .IsRequired();

        builder.HasOne<Application>()
            .WithMany()
            .HasForeignKey(endpoint => endpoint.ApplicationId)
            .OnDelete(DeleteBehavior.Restrict);

        // Every endpoint query is filtered by application and almost always by live rows only.
        builder.HasIndex(endpoint => new { endpoint.ApplicationId, endpoint.DeletedAt });
    }
}
