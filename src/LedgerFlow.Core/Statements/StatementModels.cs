using LedgerFlow.Core.Accounts;
using LedgerFlow.Core.Entries;

namespace LedgerFlow.Core.Statements;

public sealed record StatementLine(
    Guid LineId,
    Guid EntryId,
    string Reference,
    EntryDirection Direction,
    long AmountMinor,
    long BalanceAfterMinor,
    DateTimeOffset PostedAt);

public sealed record StatementPage(
    AccountResponse Account,
    IReadOnlyList<StatementLine> Lines,
    string? NextCursor);

public interface IAccountStatementQueries
{
    Task<AccountResponse?> FindAccountAsync(Guid accountId, CancellationToken cancellationToken);

    Task<IReadOnlyList<StatementLine>> GetStatementLinesAsync(
        Guid accountId,
        StatementCursor? after,
        int limit,
        CancellationToken cancellationToken);
}
