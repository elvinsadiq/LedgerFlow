using LedgerFlow.Core.Common;

namespace LedgerFlow.Core.Reports;

public sealed class LedgerReportService(ILedgerReportQueries queries, TimeProvider timeProvider)
{
    private const int MaxRangeDays = 366;
    private const int DefaultRangeDays = 30;

    public async Task<Result<TrialBalanceReport>> GetTrialBalanceAsync(
        string? currency,
        CancellationToken cancellationToken)
    {
        if (!TryNormalizeCurrency(currency, out var normalized))
        {
            return Result<TrialBalanceReport>.Failure(InvalidCurrency());
        }

        var rows = await queries.GetTrialBalanceRowsAsync(normalized, cancellationToken);
        return Result<TrialBalanceReport>.Success(TrialBalanceReport.From(rows));
    }

    public async Task<Result<IReadOnlyList<DailyVolumeBucket>>> GetDailyVolumeAsync(
        DateOnly? from,
        DateOnly? to,
        string? currency,
        CancellationToken cancellationToken)
    {
        if (!TryNormalizeCurrency(currency, out var normalized))
        {
            return Result<IReadOnlyList<DailyVolumeBucket>>.Failure(InvalidCurrency());
        }

        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        var toDay = to ?? today;
        var fromDay = from ?? toDay.AddDays(-(DefaultRangeDays - 1));

        if (fromDay > toDay || toDay.DayNumber - fromDay.DayNumber >= MaxRangeDays)
        {
            return Result<IReadOnlyList<DailyVolumeBucket>>.Failure(new DomainError(
                "invalid_date_range",
                $"'from' must not be after 'to', and the range cannot exceed {MaxRangeDays} days.",
                ErrorKind.Validation));
        }

        var fromInclusive = new DateTimeOffset(fromDay.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var toExclusive = new DateTimeOffset(toDay.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);

        var buckets = await queries.GetDailyVolumeAsync(fromInclusive, toExclusive, normalized, cancellationToken);
        return Result<IReadOnlyList<DailyVolumeBucket>>.Success(buckets);
    }

    private static bool TryNormalizeCurrency(string? currency, out string? normalized)
    {
        normalized = null;
        if (currency is null)
        {
            return true;
        }

        var candidate = currency.Trim().ToUpperInvariant();
        if (candidate.Length != 3 || !candidate.All(ch => ch is >= 'A' and <= 'Z'))
        {
            return false;
        }

        normalized = candidate;
        return true;
    }

    private static DomainError InvalidCurrency() =>
        new("invalid_currency", "Currency must be a 3-letter ISO-4217 code.", ErrorKind.Validation);
}
