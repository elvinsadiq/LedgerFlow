namespace LedgerFlow.Core.Checkpoints;

public sealed class AccountCheckpoint
{
    private AccountCheckpoint()
    {
    }

    private AccountCheckpoint(
        Guid id,
        Guid accountId,
        DateTimeOffset asOfPostedAt,
        Guid lastLineId,
        long balanceMinor,
        DateTimeOffset createdAt)
    {
        Id = id;
        AccountId = accountId;
        AsOfPostedAt = asOfPostedAt;
        LastLineId = lastLineId;
        BalanceMinor = balanceMinor;
        CreatedAt = createdAt;
    }

    public Guid Id { get; private set; }
    public Guid AccountId { get; private set; }
    public DateTimeOffset AsOfPostedAt { get; private set; }
    public Guid LastLineId { get; private set; }
    public long BalanceMinor { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public static AccountCheckpoint Create(
        Guid accountId,
        DateTimeOffset asOfPostedAt,
        Guid lastLineId,
        long balanceMinor,
        DateTimeOffset createdAt) =>
        new(
            Guid.CreateVersion7(createdAt),
            accountId,
            asOfPostedAt,
            lastLineId,
            balanceMinor,
            createdAt);
}
