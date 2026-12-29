namespace LedgerFlow.Core.Checkpoints;

public sealed record LatestAccountLine(
    Guid LineId,
    DateTimeOffset PostedAt,
    long BalanceAfterMinor);

public sealed record CheckpointResponse(
    Guid Id,
    Guid AccountId,
    DateTimeOffset AsOfPostedAt,
    Guid LastLineId,
    long BalanceMinor,
    DateTimeOffset CreatedAt);

public sealed record HistoricalBalanceResponse(
    Guid AccountId,
    string Currency,
    DateTimeOffset AsOf,
    long BalanceMinor,
    Guid? UsedCheckpointId,
    long DeltaLineCount);

public interface IAccountCheckpointStore
{
    Task<LatestAccountLine?> FindLatestLineAsync(Guid accountId, CancellationToken cancellationToken);
    Task AddAsync(AccountCheckpoint checkpoint, CancellationToken cancellationToken);
}

public interface IHistoricalBalanceQueries
{
    Task<HistoricalBalanceResponse?> GetBalanceAsOfAsync(
        Guid accountId,
        DateTimeOffset asOfUtc,
        CancellationToken cancellationToken);
}
