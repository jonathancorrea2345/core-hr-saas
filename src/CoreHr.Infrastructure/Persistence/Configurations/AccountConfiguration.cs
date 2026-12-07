using CoreHr.Domain.Companies;
using CoreHr.Infrastructure.Accounts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CoreHr.Infrastructure.Persistence.Configurations;

internal sealed class AccountConfiguration : IEntityTypeConfiguration<Account>
{
    public void Configure(EntityTypeBuilder<Account> builder)
    {
        builder.ToTable("accounts");
        builder.HasKey(account => account.Id);

        builder.Property(account => account.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(account => account.TenantId).HasColumnName("tenant_id");
        builder.Property(account => account.Role).HasColumnName("role").HasConversion<string>();
        builder.Property(account => account.MustChangePassword).HasColumnName("must_change_password").HasDefaultValue(false);
        builder.Property(account => account.DeactivatedAt).HasColumnName("deactivated_at");
        builder.Property(account => account.UserName).HasColumnName("user_name");
        builder.Property(account => account.NormalizedUserName).HasColumnName("normalized_user_name");
        builder.Property(account => account.Email).HasColumnName("email");
        builder.Property(account => account.NormalizedEmail).HasColumnName("normalized_email");
        builder.Property(account => account.EmailConfirmed).HasColumnName("email_confirmed");
        builder.Property(account => account.PasswordHash).HasColumnName("password_hash");
        builder.Property(account => account.SecurityStamp).HasColumnName("security_stamp");
        builder.Property(account => account.ConcurrencyStamp).HasColumnName("concurrency_stamp");
        builder.Property(account => account.LockoutEnd).HasColumnName("lockout_end");
        builder.Property(account => account.LockoutEnabled).HasColumnName("lockout_enabled");
        builder.Property(account => account.AccessFailedCount).HasColumnName("access_failed_count");

        // Phones and two-factor authentication are not part of the product.
        builder.Ignore(account => account.PhoneNumber);
        builder.Ignore(account => account.PhoneNumberConfirmed);
        builder.Ignore(account => account.TwoFactorEnabled);

        // Sign-in is by email alone, so it is unique in the whole system, not per company.
        builder.HasIndex(account => account.NormalizedEmail).HasDatabaseName("IX_accounts_normalized_email").IsUnique();
        builder.HasIndex(account => account.NormalizedUserName).HasDatabaseName("IX_accounts_normalized_user_name").IsUnique();

        builder.HasOne<Company>()
            .WithMany()
            .HasForeignKey(account => account.TenantId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
