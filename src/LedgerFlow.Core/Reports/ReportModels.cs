using LedgerFlow.Core.Accounts;

namespace LedgerFlow.Core.Reports;

public sealed record TrialBalanceRow(
    Guid AccountId,
    string Code,
    string Name,
    AccountCategory Category,
    string Currency,
    long TotalDebitsMinor,
    long TotalCreditsMinor,
    long BalanceMinor);

public sealed record CurrencyTotals(
    string Currency,
    long TotalDebitsMinor,
    long TotalCreditsMinor,
    bool IsBalanced);

public sealed record TrialBalanceReport(
    IReadOnlyList<TrialBalanceRow> Rows,
    IReadOnlyList<CurrencyTotals> Totals)
{
    public static TrialBalanceReport From(IReadOnlyList<TrialBalanceRow> rows)
    {
        var totals = rows
            .GroupBy(x => x.Currency)
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g =>
            {
                var debits = g.Sum(x => x.TotalDebitsMinor);
                var credits = g.Sum(x => x.TotalCreditsMinor);
                return new CurrencyTotals(g.Key, debits, credits, debits == credits);
            })
            .ToArray();

        return new TrialBalanceReport(rows, totals);
    }
}

public sealed record DailyVolumeBucket(
    string Day,
    string Currency,
    long EntryCount,
    long VolumeMinor);

public interface ILedgerReportQueries
{
    Task<IReadOnlyList<TrialBalanceRow>> GetTrialBalanceRowsAsync(
        string? currency,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<DailyVolumeBucket>> GetDailyVolumeAsync(
        DateTimeOffset fromInclusive,
        DateTimeOffset toExclusive,
        string? currency,
        CancellationToken cancellationToken);
}
