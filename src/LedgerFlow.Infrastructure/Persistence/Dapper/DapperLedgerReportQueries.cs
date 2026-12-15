using Dapper;
using LedgerFlow.Core.Accounts;
using LedgerFlow.Core.Reports;
using Npgsql;

namespace LedgerFlow.Infrastructure.Persistence.Dapper;

internal sealed class DapperLedgerReportQueries(NpgsqlDataSource dataSource) : ILedgerReportQueries
{
    private const string TrialBalanceSql = """
        SELECT a.id AS AccountId, a.code AS Code, a.name AS Name, a.category AS Category,
               a.currency AS Currency,
               COALESCE(SUM(l.amount_minor) FILTER (WHERE l.direction = 'debit'), 0)::bigint AS TotalDebitsMinor,
               COALESCE(SUM(l.amount_minor) FILTER (WHERE l.direction = 'credit'), 0)::bigint AS TotalCreditsMinor,
               a.balance_minor AS BalanceMinor
        FROM accounts a
        LEFT JOIN ledger_lines l ON l.account_id = a.id
        WHERE (@Currency::text IS NULL OR a.currency = @Currency::text)
        GROUP BY a.id
        ORDER BY a.code
        """;

    private const string DailyVolumeSql = """
        SELECT to_char(date_trunc('day', e.posted_at AT TIME ZONE 'UTC'), 'YYYY-MM-DD') AS Day,
               e.currency AS Currency,
               COUNT(DISTINCT e.id)::bigint AS EntryCount,
               COALESCE(SUM(l.amount_minor) FILTER (WHERE l.direction = 'debit'), 0)::bigint AS VolumeMinor
        FROM journal_entries e
        JOIN ledger_lines l ON l.journal_entry_id = e.id
        WHERE e.posted_at >= @From AND e.posted_at < @To
          AND (@Currency::text IS NULL OR e.currency = @Currency::text)
        GROUP BY 1, 2
        ORDER BY 1 DESC, 2
        """;

    public async Task<IReadOnlyList<TrialBalanceRow>> GetTrialBalanceRowsAsync(
        string? currency,
        CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var rows = await connection.QueryAsync<TrialRow>(
            new CommandDefinition(TrialBalanceSql, new { Currency = currency }, cancellationToken: cancellationToken));

        return rows
            .Select(row => new TrialBalanceRow(
                row.AccountId,
                row.Code,
                row.Name,
                Enum.Parse<AccountCategory>(row.Category, ignoreCase: true),
                row.Currency,
                row.TotalDebitsMinor,
                row.TotalCreditsMinor,
                row.BalanceMinor))
            .ToArray();
    }

    public async Task<IReadOnlyList<DailyVolumeBucket>> GetDailyVolumeAsync(
        DateTimeOffset fromInclusive,
        DateTimeOffset toExclusive,
        string? currency,
        CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var rows = await connection.QueryAsync<DailyVolumeBucket>(
            new CommandDefinition(
                DailyVolumeSql,
                new { From = fromInclusive.UtcDateTime, To = toExclusive.UtcDateTime, Currency = currency },
                cancellationToken: cancellationToken));

        return rows.ToArray();
    }

    private sealed class TrialRow
    {
        public Guid AccountId { get; set; }
        public string Code { get; set; } = "";
        public string Name { get; set; } = "";
        public string Category { get; set; } = "";
        public string Currency { get; set; } = "";
        public long TotalDebitsMinor { get; set; }
        public long TotalCreditsMinor { get; set; }
        public long BalanceMinor { get; set; }
    }
}
