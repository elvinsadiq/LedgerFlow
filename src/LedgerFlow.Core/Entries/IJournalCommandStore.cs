namespace LedgerFlow.Core.Entries;

public interface IJournalCommandStore
{
    Task<JournalEntry?> FindByIdempotencyKeyAsync(string idempotencyKey, CancellationToken cancellationToken);
    Task AddAsync(JournalEntry entry, CancellationToken cancellationToken);
}
