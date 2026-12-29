using LedgerFlow.Core.Common;
using LedgerFlow.Core.Statements;

namespace LedgerFlow.Core.Checkpoints;

public sealed class CreateAccountCheckpointHandler(
    IAccountStatementQueries statementQueries,
    IAccountCheckpointStore checkpointStore,
    TimeProvider timeProvider)
{
    public async Task<Result<CheckpointResponse>> HandleAsync(
        Guid accountId,
        CancellationToken cancellationToken)
    {
        var account = await statementQueries.FindAccountAsync(accountId, cancellationToken);
        if (account is null)
        {
            return Result<CheckpointResponse>.Failure(new DomainError(
                "account_not_found",
                $"Account '{accountId}' was not found.",
                ErrorKind.NotFound));
        }

        var latest = await checkpointStore.FindLatestLineAsync(accountId, cancellationToken);
        if (latest is null)
        {
            return Result<CheckpointResponse>.Failure(new DomainError(
                "no_ledger_lines",
                $"Account '{accountId}' has no ledger lines to checkpoint.",
                ErrorKind.Validation));
        }

        var checkpoint = AccountCheckpoint.Create(
            accountId,
            latest.PostedAt,
            latest.LineId,
            latest.BalanceAfterMinor,
            timeProvider.GetUtcNow());

        await checkpointStore.AddAsync(checkpoint, cancellationToken);

        return Result<CheckpointResponse>.Success(new CheckpointResponse(
            checkpoint.Id,
            checkpoint.AccountId,
            checkpoint.AsOfPostedAt,
            checkpoint.LastLineId,
            checkpoint.BalanceMinor,
            checkpoint.CreatedAt));
    }
}
