using LedgerFlow.Core.Common;

namespace LedgerFlow.Core.Statements;

public sealed class GetAccountStatementHandler(IAccountStatementQueries queries)
{
    public const int DefaultLimit = 50;
    public const int MaxLimit = 200;

    public async Task<Result<StatementPage>> HandleAsync(
        Guid accountId,
        string? cursor,
        int? limit,
        CancellationToken cancellationToken)
    {
        StatementCursor? after = null;
        if (cursor is not null && !StatementCursor.TryParse(cursor, out after))
        {
            return Result<StatementPage>.Failure(new DomainError(
                "invalid_cursor",
                "The pagination cursor is malformed.",
                ErrorKind.Validation));
        }

        var account = await queries.FindAccountAsync(accountId, cancellationToken);
        if (account is null)
        {
            return Result<StatementPage>.Failure(new DomainError(
                "account_not_found",
                $"Account '{accountId}' was not found.",
                ErrorKind.NotFound));
        }

        var pageSize = Math.Clamp(limit ?? DefaultLimit, 1, MaxLimit);
        var fetched = await queries.GetStatementLinesAsync(accountId, after, pageSize + 1, cancellationToken);

        var hasMore = fetched.Count > pageSize;
        var lines = hasMore ? fetched.Take(pageSize).ToArray() : fetched;
        var nextCursor = hasMore
            ? new StatementCursor(lines[^1].PostedAt, lines[^1].LineId).Encode()
            : null;

        return Result<StatementPage>.Success(new StatementPage(account, lines, nextCursor));
    }
}
