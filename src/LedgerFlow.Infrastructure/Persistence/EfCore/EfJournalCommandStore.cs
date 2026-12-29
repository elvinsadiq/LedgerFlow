using LedgerFlow.Core.Common;
using LedgerFlow.Core.Entries;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LedgerFlow.Infrastructure.Persistence.EfCore;

internal sealed class EfJournalCommandStore(LedgerDbContext dbContext) : IJournalCommandStore, IJournalReversalStore
{
    public Task<JournalEntry?> FindByIdempotencyKeyAsync(string idempotencyKey, CancellationToken cancellationToken) =>
        dbContext.JournalEntries
            .AsNoTracking()
            .Include(x => x.Lines)
            .FirstOrDefaultAsync(x => x.IdempotencyKey == idempotencyKey, cancellationToken);

    public Task<JournalEntry?> FindEntryByIdAsync(Guid entryId, CancellationToken cancellationToken) =>
        dbContext.JournalEntries
            .AsNoTracking()
            .Include(x => x.Lines)
            .FirstOrDefaultAsync(x => x.Id == entryId, cancellationToken);

    public Task<bool> ExistsReversalOfAsync(Guid originalEntryId, CancellationToken cancellationToken) =>
        dbContext.JournalEntries
            .AsNoTracking()
            .AnyAsync(x => x.ReversalOfEntryId == originalEntryId, cancellationToken);

    public async Task AddAsync(JournalEntry entry, CancellationToken cancellationToken)
    {
        dbContext.JournalEntries.Add(entry);

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            dbContext.ChangeTracker.Clear();
            throw new DuplicateResourceException(entry.IdempotencyKey, ex);
        }
    }
}
