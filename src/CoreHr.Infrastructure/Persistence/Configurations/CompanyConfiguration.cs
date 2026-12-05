using CoreHr.Domain.Companies;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CoreHr.Infrastructure.Persistence.Configurations;

internal sealed class CompanyConfiguration : IEntityTypeConfiguration<Company>
{
    public void Configure(EntityTypeBuilder<Company> builder)
    {
        builder.ToTable("companies");
        builder.HasKey(company => company.Id);

        builder.Property(company => company.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(company => company.Identifier).HasColumnName("identifier");
        builder.Property(company => company.Name).HasColumnName("name");
        builder.Property(company => company.TimeZone).HasColumnName("time_zone");
        builder.Property(company => company.DefaultLanguage).HasColumnName("default_language");
        builder.Property(company => company.Status).HasColumnName("status").HasConversion<string>();
        builder.Property(company => company.CreatedAt).HasColumnName("created_at");

        builder.HasIndex(company => company.Identifier).IsUnique();
    }
}
