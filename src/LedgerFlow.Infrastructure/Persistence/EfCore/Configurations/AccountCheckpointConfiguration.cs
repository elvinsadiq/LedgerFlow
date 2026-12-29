using LedgerFlow.Core.Accounts;
using LedgerFlow.Core.Checkpoints;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LedgerFlow.Infrastructure.Persistence.EfCore.Configurations;

internal sealed class AccountCheckpointConfiguration : IEntityTypeConfiguration<AccountCheckpoint>
{
    public void Configure(EntityTypeBuilder<AccountCheckpoint> builder)
    {
        builder.ToTable("account_checkpoints");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();

        builder.Property(x => x.AccountId)
            .HasColumnName("account_id")
            .IsRequired();

        builder.Property(x => x.AsOfPostedAt)
            .HasColumnName("as_of_posted_at")
            .IsRequired();

        builder.Property(x => x.LastLineId)
            .HasColumnName("last_line_id")
            .IsRequired();

        builder.Property(x => x.BalanceMinor)
            .HasColumnName("balance_minor")
            .IsRequired();

        builder.Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .IsRequired();

        builder.HasOne<Account>()
            .WithMany()
            .HasForeignKey(x => x.AccountId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.AccountId, x.AsOfPostedAt, x.LastLineId })
            .IsDescending(false, true, true)
            .HasDatabaseName("ix_account_checkpoints_account_asof_line");
    }
}
