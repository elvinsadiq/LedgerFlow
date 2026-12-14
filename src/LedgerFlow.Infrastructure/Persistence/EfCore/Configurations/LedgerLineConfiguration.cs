using LedgerFlow.Core.Accounts;
using LedgerFlow.Core.Entries;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LedgerFlow.Infrastructure.Persistence.EfCore.Configurations;

internal sealed class LedgerLineConfiguration : IEntityTypeConfiguration<LedgerLine>
{
    public void Configure(EntityTypeBuilder<LedgerLine> builder)
    {
        builder.ToTable("ledger_lines", table =>
        {
            table.HasCheckConstraint("ck_ledger_lines_amount_positive", "amount_minor > 0");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();

        builder.Property(x => x.JournalEntryId)
            .HasColumnName("journal_entry_id")
            .IsRequired();

        builder.Property(x => x.AccountId)
            .HasColumnName("account_id")
            .IsRequired();

        builder.Property(x => x.Direction)
            .HasColumnName("direction")
            .HasMaxLength(16)
            .HasConversion(
                v => v.ToString().ToLowerInvariant(),
                v => Enum.Parse<EntryDirection>(v, true))
            .IsRequired();

        builder.Property(x => x.AmountMinor)
            .HasColumnName("amount_minor")
            .IsRequired();

        builder.Property(x => x.BalanceAfterMinor)
            .HasColumnName("balance_after_minor")
            .IsRequired();

        builder.Property(x => x.PostedAt)
            .HasColumnName("posted_at")
            .IsRequired();

        builder.HasOne<Account>()
            .WithMany()
            .HasForeignKey(x => x.AccountId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.AccountId, x.PostedAt, x.Id })
            .IsDescending(false, true, true)
            .HasDatabaseName("ix_ledger_lines_account_posted_id");
    }
}
