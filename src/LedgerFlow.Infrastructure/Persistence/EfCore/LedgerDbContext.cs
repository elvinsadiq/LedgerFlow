using LedgerFlow.Core.Accounts;
using Microsoft.EntityFrameworkCore;

namespace LedgerFlow.Infrastructure.Persistence.EfCore;

public sealed class LedgerDbContext(DbContextOptions<LedgerDbContext> options) : DbContext(options)
{
    public DbSet<Account> Accounts => Set<Account>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(LedgerDbContext).Assembly);
    }
}
