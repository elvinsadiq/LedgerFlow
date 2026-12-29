namespace LedgerFlow.Core.Entries;

public interface IJournalReversalStore
{
    Task<JournalEntry?> FindEntryByIdAsync(Guid entryId, CancellationToken cancellationToken);
    Task<bool> ExistsReversalOfAsync(Guid originalEntryId, CancellationToken cancellationToken);
}
