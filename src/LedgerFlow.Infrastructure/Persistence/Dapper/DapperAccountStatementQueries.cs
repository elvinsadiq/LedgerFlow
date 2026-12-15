using Dapper;
using LedgerFlow.Core.Accounts;
using LedgerFlow.Core.Entries;
using LedgerFlow.Core.Statements;
using Npgsql;

namespace LedgerFlow.Infrastructure.Persistence.Dapper;

internal sealed class DapperAccountStatementQueries(NpgsqlDataSource dataSource) : IAccountStatementQueries
{
    private const string AccountSql = """
        SELECT id AS Id, code AS Code, name AS Name, category AS Category, currency AS Currency,
               balance_minor AS BalanceMinor, status AS Status, created_at AS CreatedAt
        FROM accounts
        WHERE id = @Id
        """;

    private const string FirstPageSql = """
        SELECT l.id AS LineId, l.journal_entry_id AS EntryId, e.reference AS Reference,
               l.direction AS Direction, l.amount_minor AS AmountMinor,
               l.balance_after_minor AS BalanceAfterMinor, l.posted_at AS PostedAt
        FROM ledger_lines l
        JOIN journal_entries e ON e.id = l.journal_entry_id
        WHERE l.account_id = @AccountId
        ORDER BY l.posted_at DESC, l.id DESC
        LIMIT @Limit
        """;

    // Row-value comparison matches the (account_id, posted_at DESC, id DESC) index order,
    // so deep pages stay index range scans instead of OFFSET skips.
    private const string NextPageSql = """
        SELECT l.id AS LineId, l.journal_entry_id AS EntryId, e.reference AS Reference,
               l.direction AS Direction, l.amount_minor AS AmountMinor,
               l.balance_after_minor AS BalanceAfterMinor, l.posted_at AS PostedAt
        FROM ledger_lines l
        JOIN journal_entries e ON e.id = l.journal_entry_id
        WHERE l.account_id = @AccountId
          AND (l.posted_at, l.id) < (@PostedAt, @LineId)
        ORDER BY l.posted_at DESC, l.id DESC
        LIMIT @Limit
        """;

    public async Task<AccountResponse?> FindAccountAsync(Guid accountId, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var row = await connection.QuerySingleOrDefaultAsync<AccountRow>(
            new CommandDefinition(AccountSql, new { Id = accountId }, cancellationToken: cancellationToken));

        return row is null
            ? null
            : new AccountResponse(
                row.Id,
                row.Code,
                row.Name,
                Enum.Parse<AccountCategory>(row.Category, ignoreCase: true),
                row.Currency,
                row.BalanceMinor,
                Enum.Parse<AccountStatus>(row.Status, ignoreCase: true),
                new DateTimeOffset(DateTime.SpecifyKind(row.CreatedAt, DateTimeKind.Utc)));
    }

    public async Task<IReadOnlyList<StatementLine>> GetStatementLinesAsync(
        Guid accountId,
        StatementCursor? after,
        int limit,
        CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);

        var command = after is null
            ? new CommandDefinition(FirstPageSql, new { AccountId = accountId, Limit = limit }, cancellationToken: cancellationToken)
            : new CommandDefinition(
                NextPageSql,
                new
                {
                    AccountId = accountId,
                    PostedAt = after.PostedAt.UtcDateTime,
                    LineId = after.LineId,
                    Limit = limit,
                },
                cancellationToken: cancellationToken);

        var rows = await connection.QueryAsync<LineRow>(command);
        return rows
            .Select(row => new StatementLine(
                row.LineId,
                row.EntryId,
                row.Reference,
                Enum.Parse<EntryDirection>(row.Direction, ignoreCase: true),
                row.AmountMinor,
                row.BalanceAfterMinor,
                new DateTimeOffset(DateTime.SpecifyKind(row.PostedAt, DateTimeKind.Utc))))
            .ToArray();
    }

    private sealed class AccountRow
    {
        public Guid Id { get; set; }
        public string Code { get; set; } = "";
        public string Name { get; set; } = "";
        public string Category { get; set; } = "";
        public string Currency { get; set; } = "";
        public long BalanceMinor { get; set; }
        public string Status { get; set; } = "";
        public DateTime CreatedAt { get; set; }
    }

    private sealed class LineRow
    {
        public Guid LineId { get; set; }
        public Guid EntryId { get; set; }
        public string Reference { get; set; } = "";
        public string Direction { get; set; } = "";
        public long AmountMinor { get; set; }
        public long BalanceAfterMinor { get; set; }
        public DateTime PostedAt { get; set; }
    }
}
