using Dapper;
using LedgerFlow.Core.Checkpoints;
using Npgsql;

namespace LedgerFlow.Infrastructure.Persistence.Dapper;

internal sealed class DapperHistoricalBalanceQueries(NpgsqlDataSource dataSource) : IHistoricalBalanceQueries
{
    // Picks the latest checkpoint at or before @AsOf and folds only strictly newer lines
    // using the (posted_at, id) tuple order so ties at checkpoint boundaries stay exact.
    private const string HistoricalBalanceSql = """
        WITH acct AS (
            SELECT id, currency, category
            FROM accounts
            WHERE id = @AccountId
        ),
        cp AS (
            SELECT id, as_of_posted_at, last_line_id, balance_minor
            FROM account_checkpoints
            WHERE account_id = @AccountId
              AND as_of_posted_at <= @AsOf
            ORDER BY as_of_posted_at DESC, last_line_id DESC
            LIMIT 1
        ),
        delta AS (
            SELECT
                COUNT(l.id)::bigint AS delta_count,
                COALESCE(SUM(
                    CASE
                        WHEN (a.category IN ('asset', 'expense')) = (l.direction = 'debit')
                            THEN l.amount_minor
                        ELSE -l.amount_minor
                    END
                ), 0)::bigint AS delta_minor
            FROM acct a
            JOIN ledger_lines l ON l.account_id = a.id
            LEFT JOIN cp ON TRUE
            WHERE l.posted_at <= @AsOf
              AND (cp.id IS NULL OR (l.posted_at, l.id) > (cp.as_of_posted_at, cp.last_line_id))
        )
        SELECT a.id AS AccountId,
               a.currency AS Currency,
               (COALESCE(cp.balance_minor, 0) + delta.delta_minor)::bigint AS BalanceMinor,
               cp.id AS UsedCheckpointId,
               delta.delta_count AS DeltaLineCount
        FROM acct a
        CROSS JOIN delta
        LEFT JOIN cp ON TRUE
        """;

    public async Task<HistoricalBalanceResponse?> GetBalanceAsOfAsync(
        Guid accountId,
        DateTimeOffset asOfUtc,
        CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var row = await connection.QuerySingleOrDefaultAsync<BalanceRow>(
            new CommandDefinition(
                HistoricalBalanceSql,
                new { AccountId = accountId, AsOf = asOfUtc.UtcDateTime },
                cancellationToken: cancellationToken));

        return row is null
            ? null
            : new HistoricalBalanceResponse(
                row.AccountId,
                row.Currency,
                asOfUtc,
                row.BalanceMinor,
                row.UsedCheckpointId,
                row.DeltaLineCount);
    }

    private sealed class BalanceRow
    {
        public Guid AccountId { get; set; }
        public string Currency { get; set; } = string.Empty;
        public long BalanceMinor { get; set; }
        public Guid? UsedCheckpointId { get; set; }
        public long DeltaLineCount { get; set; }
    }
}
