using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Thumela.Core.Applications;

namespace Thumela.Infrastructure.Persistence.Configurations;

internal sealed class ApplicationConfiguration : IEntityTypeConfiguration<Application>
{
    public void Configure(EntityTypeBuilder<Application> builder)
    {
        builder.ToTable("applications");
        builder.HasKey(application => application.Id);

        builder.Property(application => application.Name).IsRequired().HasMaxLength(200);
        builder.Property(application => application.CreatedAt).IsRequired();

        builder.HasData(new
        {
            Id = SeedData.DevelopmentApplicationId,
            Name = "Development sender",
            CreatedAt = SeedData.SeededAt,
        });
    }
}
