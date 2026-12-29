using LedgerFlow.Core.Entries;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LedgerFlow.Infrastructure.Persistence.EfCore.Configurations;

internal sealed class JournalEntryConfiguration : IEntityTypeConfiguration<JournalEntry>
{
    public void Configure(EntityTypeBuilder<JournalEntry> builder)
    {
        builder.ToTable("journal_entries");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();

        builder.Property(x => x.IdempotencyKey)
            .HasColumnName("idempotency_key")
            .HasMaxLength(128)
            .IsRequired();

        builder.HasIndex(x => x.IdempotencyKey)
            .IsUnique()
            .HasDatabaseName("ix_journal_entries_idempotency_key");

        builder.Property(x => x.Reference)
            .HasColumnName("reference")
            .HasMaxLength(128)
            .IsRequired();

        builder.Property(x => x.Description)
            .HasColumnName("description")
            .HasMaxLength(500);

        builder.Property(x => x.Currency)
            .HasColumnName("currency")
            .HasColumnType("char(3)")
            .IsFixedLength()
            .HasMaxLength(3)
            .IsRequired();

        builder.Property(x => x.PayloadHash)
            .HasColumnName("payload_hash")
            .HasMaxLength(64)
            .IsRequired();

        builder.Property(x => x.PostedAt)
            .HasColumnName("posted_at")
            .IsRequired();

        builder.HasIndex(x => x.PostedAt)
            .HasDatabaseName("ix_journal_entries_posted_at");

        builder.Property(x => x.ReversalOfEntryId)
            .HasColumnName("reversal_of_entry_id");

        builder.HasOne<JournalEntry>()
            .WithMany()
            .HasForeignKey(x => x.ReversalOfEntryId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.ReversalOfEntryId)
            .IsUnique()
            .HasFilter("reversal_of_entry_id IS NOT NULL")
            .HasDatabaseName("ix_journal_entries_reversal_of_entry_id");

        builder.HasMany(x => x.Lines)
            .WithOne()
            .HasForeignKey(x => x.JournalEntryId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Navigation(x => x.Lines)
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
