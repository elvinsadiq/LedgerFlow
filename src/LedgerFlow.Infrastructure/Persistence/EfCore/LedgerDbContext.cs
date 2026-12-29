using LedgerFlow.Core.Accounts;
using LedgerFlow.Core.Checkpoints;
using LedgerFlow.Core.Entries;
using Microsoft.EntityFrameworkCore;

namespace LedgerFlow.Infrastructure.Persistence.EfCore;

public sealed class LedgerDbContext(DbContextOptions<LedgerDbContext> options) : DbContext(options)
{
    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<JournalEntry> JournalEntries => Set<JournalEntry>();
    public DbSet<LedgerLine> LedgerLines => Set<LedgerLine>();
    public DbSet<AccountCheckpoint> AccountCheckpoints => Set<AccountCheckpoint>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(LedgerDbContext).Assembly);
    }
}
