using LedgerFlow.Core.Common;

namespace LedgerFlow.Core.Checkpoints;

public sealed class GetHistoricalBalanceHandler(
    IHistoricalBalanceQueries queries,
    TimeProvider timeProvider)
{
    public async Task<Result<HistoricalBalanceResponse>> HandleAsync(
        Guid accountId,
        DateTimeOffset? asOf,
        CancellationToken cancellationToken)
    {
        var asOfUtc = (asOf ?? timeProvider.GetUtcNow()).ToUniversalTime();
        var balance = await queries.GetBalanceAsOfAsync(accountId, asOfUtc, cancellationToken);
        if (balance is null)
        {
            return Result<HistoricalBalanceResponse>.Failure(new DomainError(
                "account_not_found",
                $"Account '{accountId}' was not found.",
                ErrorKind.NotFound));
        }

        return Result<HistoricalBalanceResponse>.Success(balance);
    }
}
