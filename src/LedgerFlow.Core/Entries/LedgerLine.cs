namespace LedgerFlow.Core.Entries;

public sealed class LedgerLine
{
    private LedgerLine()
    {
    }

    internal LedgerLine(
        Guid id,
        Guid journalEntryId,
        Guid accountId,
        EntryDirection direction,
        long amountMinor,
        DateTimeOffset postedAt)
    {
        Id = id;
        JournalEntryId = journalEntryId;
        AccountId = accountId;
        Direction = direction;
        AmountMinor = amountMinor;
        PostedAt = postedAt;
    }

    public Guid Id { get; private set; }
    public Guid JournalEntryId { get; private set; }
    public Guid AccountId { get; private set; }
    public EntryDirection Direction { get; private set; }
    public long AmountMinor { get; private set; }
    public long BalanceAfterMinor { get; private set; }
    public DateTimeOffset PostedAt { get; private set; }

    internal void SetBalanceAfter(long balanceAfterMinor)
    {
        BalanceAfterMinor = balanceAfterMinor;
    }
}
