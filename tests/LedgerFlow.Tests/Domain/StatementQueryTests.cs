using System.Buffers.Text;
using System.Text;
using LedgerFlow.Core.Accounts;
using LedgerFlow.Core.Common;
using LedgerFlow.Core.Entries;
using LedgerFlow.Core.Statements;
using Xunit;

namespace LedgerFlow.Tests.Domain;

public sealed class StatementQueryTests
{
    private static readonly DateTimeOffset BaseTime = new(2026, 12, 10, 14, 30, 0, TimeSpan.Zero);

    [Fact]
    public void StatementCursor_EncodeAndTryParse_RoundTripsUtcTicksAndLineId()
    {
        var nonUtc = new DateTimeOffset(2026, 12, 10, 18, 30, 45, 123, TimeSpan.FromHours(4));
        var lineId = Guid.Parse("01950000-0000-7000-8000-000000000042");
        var original = new StatementCursor(nonUtc, lineId);

        var encoded = original.Encode();
        var parsedOk = StatementCursor.TryParse(encoded, out var parsed);

        Assert.True(parsedOk);
        Assert.NotNull(parsed);
        Assert.Equal(nonUtc.UtcTicks, parsed.PostedAt.UtcTicks);
        Assert.Equal(TimeSpan.Zero, parsed.PostedAt.Offset);
        Assert.Equal(lineId, parsed.LineId);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not!valid!base64")]
    public void StatementCursor_TryParse_RejectsEmptyOrMalformedInput(string? raw)
    {
        Assert.False(StatementCursor.TryParse(raw, out var cursor));
        Assert.Null(cursor);
    }

    [Fact]
    public void StatementCursor_TryParse_RejectsInvalidPayloadFormatsAndOutOfRangeValues()
    {
        var validLineId = Guid.Parse("01950000-0000-7000-8000-000000000042");
        var oversized = new string('A', 129);
        var missingSeparator = Base64Url.EncodeToString(Encoding.ASCII.GetBytes("123456"));
        var extraSegments = Base64Url.EncodeToString(Encoding.ASCII.GetBytes($"123456:{validLineId:N}:extra"));
        var negativeTicks = Base64Url.EncodeToString(Encoding.ASCII.GetBytes($"-1:{validLineId:N}"));
        var overflowTicks = Base64Url.EncodeToString(
            Encoding.ASCII.GetBytes($"{(ulong)DateTime.MaxValue.Ticks + 1}:{validLineId:N}"));
        var hyphenatedGuid = Base64Url.EncodeToString(
            Encoding.ASCII.GetBytes($"{BaseTime.UtcTicks}:{validLineId:D}"));

        string[] invalidInputs =
        [
            oversized,
            missingSeparator,
            extraSegments,
            negativeTicks,
            overflowTicks,
            hyphenatedGuid,
        ];

        foreach (var input in invalidInputs)
        {
            Assert.False(StatementCursor.TryParse(input, out var parsed));
            Assert.Null(parsed);
        }
    }

    [Fact]
    public async Task GetAccountStatementHandler_ReturnsValidationError_ForMalformedCursorWithoutQueryingStore()
    {
        var queries = new StubStatementQueries(CreateAccountResponse());
        var handler = new GetAccountStatementHandler(queries);

        var result = await handler.HandleAsync(queries.Account!.Id, "bad_cursor!", 10, CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Equal("invalid_cursor", result.Error.Code);
        Assert.Equal(ErrorKind.Validation, result.Error.Kind);
        Assert.Equal(0, queries.FindAccountCalls);
        Assert.Equal(0, queries.GetLinesCalls);
    }

    [Fact]
    public async Task GetAccountStatementHandler_ReturnsNotFound_WhenAccountDoesNotExist()
    {
        var queries = new StubStatementQueries(account: null);
        var handler = new GetAccountStatementHandler(queries);

        var result = await handler.HandleAsync(Guid.CreateVersion7(BaseTime), null, 10, CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Equal("account_not_found", result.Error.Code);
        Assert.Equal(ErrorKind.NotFound, result.Error.Kind);
        Assert.Equal(1, queries.FindAccountCalls);
        Assert.Equal(0, queries.GetLinesCalls);
    }

    [Theory]
    [InlineData(null, GetAccountStatementHandler.DefaultLimit + 1)]
    [InlineData(0, 2)]
    [InlineData(-10, 2)]
    [InlineData(25, 26)]
    [InlineData(500, GetAccountStatementHandler.MaxLimit + 1)]
    public async Task GetAccountStatementHandler_ClampsPageSizeAndFetchesLookaheadRow(
        int? requestedLimit,
        int expectedQueryLimit)
    {
        var account = CreateAccountResponse();
        var queries = new StubStatementQueries(account);
        var handler = new GetAccountStatementHandler(queries);

        var result = await handler.HandleAsync(account.Id, null, requestedLimit, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(expectedQueryLimit, queries.LastRequestedLimit);
        Assert.Null(result.Value.NextCursor);
    }

    [Fact]
    public async Task GetAccountStatementHandler_SetsNextCursorFromLastReturnedLine_WhenLookaheadRowPresent()
    {
        var account = CreateAccountResponse();
        var lines = new[]
        {
            CreateLine(BaseTime.AddMinutes(3), "01950000-0000-7000-8000-000000000003", 300),
            CreateLine(BaseTime.AddMinutes(2), "01950000-0000-7000-8000-000000000002", 200),
            CreateLine(BaseTime.AddMinutes(1), "01950000-0000-7000-8000-000000000001", 100),
        };
        var queries = new StubStatementQueries(account, lines);
        var handler = new GetAccountStatementHandler(queries);

        var result = await handler.HandleAsync(account.Id, null, 2, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Value.Lines.Count);
        Assert.Equal(lines[0].LineId, result.Value.Lines[0].LineId);
        Assert.Equal(lines[1].LineId, result.Value.Lines[1].LineId);
        Assert.NotNull(result.Value.NextCursor);

        Assert.True(StatementCursor.TryParse(result.Value.NextCursor, out var nextCursor));
        Assert.NotNull(nextCursor);
        Assert.Equal(lines[1].PostedAt.UtcTicks, nextCursor.PostedAt.UtcTicks);
        Assert.Equal(lines[1].LineId, nextCursor.LineId);
    }

    [Fact]
    public async Task GetAccountStatementHandler_ReturnsNullNextCursor_WhenAtEndOfResults()
    {
        var account = CreateAccountResponse();
        var lines = new[]
        {
            CreateLine(BaseTime.AddMinutes(2), "01950000-0000-7000-8000-000000000002", 200),
            CreateLine(BaseTime.AddMinutes(1), "01950000-0000-7000-8000-000000000001", 100),
        };
        var queries = new StubStatementQueries(account, lines);
        var handler = new GetAccountStatementHandler(queries);

        var result = await handler.HandleAsync(account.Id, null, 2, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Value.Lines.Count);
        Assert.Null(result.Value.NextCursor);
    }

    private static AccountResponse CreateAccountResponse() =>
        new(
            Guid.Parse("01950000-0000-7000-8000-000000000010"),
            "CASH-USD",
            "Operating Cash",
            AccountCategory.Asset,
            "USD",
            600,
            AccountStatus.Active,
            BaseTime);

    private static StatementLine CreateLine(DateTimeOffset postedAt, string id, long balanceAfter) =>
        new(
            Guid.Parse(id),
            Guid.CreateVersion7(postedAt),
            $"REF-{balanceAfter}",
            EntryDirection.Debit,
            100,
            balanceAfter,
            postedAt);

    private sealed class StubStatementQueries(AccountResponse? account, params StatementLine[] lines)
        : IAccountStatementQueries
    {
        public AccountResponse? Account { get; } = account;
        public int FindAccountCalls { get; private set; }
        public int GetLinesCalls { get; private set; }
        public int LastRequestedLimit { get; private set; }

        public Task<AccountResponse?> FindAccountAsync(Guid accountId, CancellationToken cancellationToken)
        {
            FindAccountCalls++;
            return Task.FromResult(Account is not null && Account.Id == accountId ? Account : null);
        }

        public Task<IReadOnlyList<StatementLine>> GetStatementLinesAsync(
            Guid accountId,
            StatementCursor? after,
            int limit,
            CancellationToken cancellationToken)
        {
            GetLinesCalls++;
            LastRequestedLimit = limit;
            IReadOnlyList<StatementLine> slice = lines.Take(limit).ToArray();
            return Task.FromResult(slice);
        }
    }
}
