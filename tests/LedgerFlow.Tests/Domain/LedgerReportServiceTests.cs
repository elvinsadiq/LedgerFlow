using LedgerFlow.Core.Accounts;
using LedgerFlow.Core.Common;
using LedgerFlow.Core.Reports;
using Xunit;

namespace LedgerFlow.Tests.Domain;

public sealed class LedgerReportServiceTests
{
    private static readonly DateTimeOffset FixedUtcNow = new(2026, 12, 15, 18, 30, 0, TimeSpan.Zero);

    [Fact]
    public void TrialBalanceReport_From_GroupsByCurrencyOrdinallyAndFlagsImbalance()
    {
        TrialBalanceRow[] rows =
        [
            new(Guid.NewGuid(), "1000-USD", "Cash USD", AccountCategory.Asset, "USD", 5000, 1000, 4000),
            new(Guid.NewGuid(), "4000-USD", "Rev USD", AccountCategory.Revenue, "USD", 1000, 5000, 4000),
            new(Guid.NewGuid(), "1000-EUR", "Cash EUR", AccountCategory.Asset, "EUR", 3000, 0, 3000),
            new(Guid.NewGuid(), "4000-EUR", "Rev EUR", AccountCategory.Revenue, "EUR", 0, 2900, 2900),
        ];

        var report = TrialBalanceReport.From(rows);

        Assert.Equal(2, report.Totals.Count);

        Assert.Equal("EUR", report.Totals[0].Currency);
        Assert.Equal(3000, report.Totals[0].TotalDebitsMinor);
        Assert.Equal(2900, report.Totals[0].TotalCreditsMinor);
        Assert.False(report.Totals[0].IsBalanced);

        Assert.Equal("USD", report.Totals[1].Currency);
        Assert.Equal(6000, report.Totals[1].TotalDebitsMinor);
        Assert.Equal(6000, report.Totals[1].TotalCreditsMinor);
        Assert.True(report.Totals[1].IsBalanced);
    }

    [Fact]
    public async Task GetTrialBalanceAsync_NormalizesCurrencyAndAllowsUnfilteredNull()
    {
        var queries = new RecordingReportQueries();
        var service = new LedgerReportService(queries, new FixedTimeProvider(FixedUtcNow));

        var filtered = await service.GetTrialBalanceAsync(" usd ", CancellationToken.None);
        Assert.True(filtered.IsSuccess);
        Assert.Equal("USD", queries.LastTrialCurrency);

        var unfiltered = await service.GetTrialBalanceAsync(null, CancellationToken.None);
        Assert.True(unfiltered.IsSuccess);
        Assert.Null(queries.LastTrialCurrency);
    }

    [Theory]
    [InlineData("")]
    [InlineData("US")]
    [InlineData("EURO")]
    [InlineData("US1")]
    public async Task GetTrialBalanceAsync_RejectsInvalidCurrencyCodes(string invalidCurrency)
    {
        var queries = new RecordingReportQueries();
        var service = new LedgerReportService(queries, new FixedTimeProvider(FixedUtcNow));

        var result = await service.GetTrialBalanceAsync(invalidCurrency, CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Equal("invalid_currency", result.Error.Code);
        Assert.Equal(ErrorKind.Validation, result.Error.Kind);
        Assert.Equal(0, queries.TrialBalanceCalls);
    }

    [Fact]
    public async Task GetDailyVolumeAsync_UsesThirtyDayUtcDefaultWindow_WhenDatesOmitted()
    {
        var queries = new RecordingReportQueries();
        var service = new LedgerReportService(queries, new FixedTimeProvider(FixedUtcNow));

        var result = await service.GetDailyVolumeAsync(null, null, "eur", CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(new DateTimeOffset(2026, 11, 16, 0, 0, 0, TimeSpan.Zero), queries.LastFromInclusive);
        Assert.Equal(new DateTimeOffset(2026, 12, 16, 0, 0, 0, TimeSpan.Zero), queries.LastToExclusive);
        Assert.Equal("EUR", queries.LastDailyCurrency);
    }

    [Fact]
    public async Task GetDailyVolumeAsync_AcceptsExact366DayInclusiveRange()
    {
        var queries = new RecordingReportQueries();
        var service = new LedgerReportService(queries, new FixedTimeProvider(FixedUtcNow));
        var from = new DateOnly(2026, 1, 1);
        var to = from.AddDays(365);

        var result = await service.GetDailyVolumeAsync(from, to, null, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero), queries.LastFromInclusive);
        Assert.Equal(new DateTimeOffset(2027, 1, 2, 0, 0, 0, TimeSpan.Zero), queries.LastToExclusive);
    }

    [Fact]
    public async Task GetDailyVolumeAsync_RejectsInvertedOrOverlongRanges()
    {
        var queries = new RecordingReportQueries();
        var service = new LedgerReportService(queries, new FixedTimeProvider(FixedUtcNow));

        var inverted = await service.GetDailyVolumeAsync(
            new DateOnly(2026, 12, 15),
            new DateOnly(2026, 12, 14),
            null,
            CancellationToken.None);

        var tooLong = await service.GetDailyVolumeAsync(
            new DateOnly(2026, 1, 1),
            new DateOnly(2026, 1, 1).AddDays(366),
            null,
            CancellationToken.None);

        Assert.False(inverted.IsSuccess);
        Assert.Equal("invalid_date_range", inverted.Error.Code);
        Assert.Equal(ErrorKind.Validation, inverted.Error.Kind);

        Assert.False(tooLong.IsSuccess);
        Assert.Equal("invalid_date_range", tooLong.Error.Code);
        Assert.Equal(ErrorKind.Validation, tooLong.Error.Kind);
        Assert.Equal(0, queries.DailyVolumeCalls);
    }

    [Fact]
    public async Task GetDailyVolumeAsync_RejectsInvalidCurrency()
    {
        var queries = new RecordingReportQueries();
        var service = new LedgerReportService(queries, new FixedTimeProvider(FixedUtcNow));

        var result = await service.GetDailyVolumeAsync(null, null, "12A", CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Equal("invalid_currency", result.Error.Code);
        Assert.Equal(ErrorKind.Validation, result.Error.Kind);
        Assert.Equal(0, queries.DailyVolumeCalls);
    }

    private sealed class RecordingReportQueries : ILedgerReportQueries
    {
        public int TrialBalanceCalls { get; private set; }
        public int DailyVolumeCalls { get; private set; }
        public string? LastTrialCurrency { get; private set; }
        public DateTimeOffset LastFromInclusive { get; private set; }
        public DateTimeOffset LastToExclusive { get; private set; }
        public string? LastDailyCurrency { get; private set; }

        public Task<IReadOnlyList<TrialBalanceRow>> GetTrialBalanceRowsAsync(
            string? currency,
            CancellationToken cancellationToken)
        {
            TrialBalanceCalls++;
            LastTrialCurrency = currency;
            return Task.FromResult<IReadOnlyList<TrialBalanceRow>>([]);
        }

        public Task<IReadOnlyList<DailyVolumeBucket>> GetDailyVolumeAsync(
            DateTimeOffset fromInclusive,
            DateTimeOffset toExclusive,
            string? currency,
            CancellationToken cancellationToken)
        {
            DailyVolumeCalls++;
            LastFromInclusive = fromInclusive;
            LastToExclusive = toExclusive;
            LastDailyCurrency = currency;
            return Task.FromResult<IReadOnlyList<DailyVolumeBucket>>([]);
        }
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
