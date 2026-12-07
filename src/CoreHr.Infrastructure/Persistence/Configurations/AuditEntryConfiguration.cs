using CoreHr.Domain.Auditing;
using CoreHr.Domain.Companies;
using CoreHr.Infrastructure.Accounts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CoreHr.Infrastructure.Persistence.Configurations;

internal sealed class AuditEntryConfiguration : IEntityTypeConfiguration<AuditEntry>
{
    public void Configure(EntityTypeBuilder<AuditEntry> builder)
    {
        builder.ToTable("audit_entries");
        builder.HasKey(entry => entry.Id);

        builder.Property(entry => entry.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(entry => entry.TenantId).HasColumnName("tenant_id");
        builder.Property(entry => entry.AccountId).HasColumnName("account_id");
        builder.Property(entry => entry.OccurredAt).HasColumnName("occurred_at");
        builder.Property(entry => entry.Action).HasColumnName("action");
        builder.Property(entry => entry.Field).HasColumnName("field");
        builder.Property(entry => entry.OldValue).HasColumnName("old_value");
        builder.Property(entry => entry.NewValue).HasColumnName("new_value");
        builder.Property(entry => entry.SubjectId).HasColumnName("subject_id");

        builder.HasIndex(entry => new { entry.TenantId, entry.OccurredAt });

        builder.HasOne<Company>()
            .WithMany()
            .HasForeignKey(entry => entry.TenantId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Account>()
            .WithMany()
            .HasForeignKey(entry => entry.AccountId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
