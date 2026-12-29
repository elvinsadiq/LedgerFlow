using LedgerFlow.Core.Accounts;
using LedgerFlow.Core.Checkpoints;
using LedgerFlow.Core.Common;
using LedgerFlow.Core.Entries;
using LedgerFlow.Core.Statements;
using Xunit;

namespace LedgerFlow.Tests.Domain;

public sealed class ReversalAndCheckpointTests
{
    private static readonly DateTimeOffset BaseTime = new(2026, 12, 20, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void JournalEntry_CreateReversal_FlipsDirectionsAndPreservesAccountsAndAmounts()
    {
        var cashId = Guid.CreateVersion7(BaseTime);
        var revenueId = Guid.CreateVersion7(BaseTime.AddMilliseconds(1));

        var original = JournalEntry.Create(
            "orig-key",
            "INV-100",
            "Initial invoice",
            "USD",
            [
                new PostJournalLineCommand(cashId, EntryDirection.Debit, 4200),
                new PostJournalLineCommand(revenueId, EntryDirection.Credit, 4200),
            ],
            BaseTime).Value;

        var reversalResult = JournalEntry.CreateReversal(
            original,
            "rev-key-1",
            "Customer refund",
            BaseTime.AddMinutes(5));

        Assert.True(reversalResult.IsSuccess);
        var reversal = reversalResult.Value;

        Assert.Equal(original.Id, reversal.ReversalOfEntryId);
        Assert.Equal("rev-key-1", reversal.IdempotencyKey);
        Assert.Equal("REV-INV-100", reversal.Reference);
        Assert.Equal("Customer refund", reversal.Description);
        Assert.Equal("USD", reversal.Currency);
        Assert.Equal(2, reversal.Lines.Count);

        var cashLine = Assert.Single(reversal.Lines, x => x.AccountId == cashId);
        var revLine = Assert.Single(reversal.Lines, x => x.AccountId == revenueId);
        Assert.Equal(EntryDirection.Credit, cashLine.Direction);
        Assert.Equal(4200, cashLine.AmountMinor);
        Assert.Equal(EntryDirection.Debit, revLine.Direction);
        Assert.Equal(4200, revLine.AmountMinor);
    }

    [Fact]
    public void JournalEntry_CreateReversal_RejectsReversingAReversal()
    {
        var cashId = Guid.CreateVersion7(BaseTime);
        var revenueId = Guid.CreateVersion7(BaseTime.AddMilliseconds(1));

        var original = JournalEntry.Create(
            "orig-key",
            "INV-101",
            null,
            "USD",
            [
                new PostJournalLineCommand(cashId, EntryDirection.Debit, 1000),
                new PostJournalLineCommand(revenueId, EntryDirection.Credit, 1000),
            ],
            BaseTime).Value;

        var firstReversal = JournalEntry.CreateReversal(original, "rev-1", null, BaseTime.AddMinutes(1)).Value;
        var secondReversal = JournalEntry.CreateReversal(firstReversal, "rev-2", null, BaseTime.AddMinutes(2));

        Assert.False(secondReversal.IsSuccess);
        Assert.Equal("cannot_reverse_reversal", secondReversal.Error.Code);
        Assert.Equal(ErrorKind.Conflict, secondReversal.Error.Kind);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void JournalEntry_CreateReversal_RejectsBlankIdempotencyKey(string key)
    {
        var cashId = Guid.CreateVersion7(BaseTime);
        var revenueId = Guid.CreateVersion7(BaseTime.AddMilliseconds(1));

        var original = JournalEntry.Create(
            "orig-key",
            "INV-102",
            null,
            "USD",
            [
                new PostJournalLineCommand(cashId, EntryDirection.Debit, 500),
                new PostJournalLineCommand(revenueId, EntryDirection.Credit, 500),
            ],
            BaseTime).Value;

        var result = JournalEntry.CreateReversal(original, key, null, BaseTime.AddMinutes(1));

        Assert.False(result.IsSuccess);
        Assert.Equal("invalid_idempotency_key", result.Error.Code);
        Assert.Equal(ErrorKind.Validation, result.Error.Kind);
    }

    [Fact]
    public async Task CreateAccountCheckpointHandler_ReturnsNotFound_WhenAccountMissing()
    {
        var checkpointStore = new StubCheckpointStore(latest: null);
        var handler = new CreateAccountCheckpointHandler(
            new StubStatementQueries(account: null),
            checkpointStore,
            new FixedTimeProvider(BaseTime));

        var result = await handler.HandleAsync(Guid.CreateVersion7(BaseTime), CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Equal("account_not_found", result.Error.Code);
        Assert.Equal(ErrorKind.NotFound, result.Error.Kind);
        Assert.Null(checkpointStore.Added);
    }

    [Fact]
    public async Task CreateAccountCheckpointHandler_ReturnsValidationError_WhenAccountHasNoLines()
    {
        var account = CreateAccount();
        var checkpointStore = new StubCheckpointStore(latest: null);
        var handler = new CreateAccountCheckpointHandler(
            new StubStatementQueries(account),
            checkpointStore,
            new FixedTimeProvider(BaseTime));

        var result = await handler.HandleAsync(account.Id, CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Equal("no_ledger_lines", result.Error.Code);
        Assert.Equal(ErrorKind.Validation, result.Error.Kind);
        Assert.Null(checkpointStore.Added);
    }

    [Fact]
    public async Task CreateAccountCheckpointHandler_PersistsCheckpointFromLatestLine()
    {
        var account = CreateAccount();
        var lineId = Guid.CreateVersion7(BaseTime.AddMinutes(1));
        var latestPosted = BaseTime.AddMinutes(1);
        var checkpointTime = BaseTime.AddMinutes(10);

        var checkpointStore = new StubCheckpointStore(new LatestAccountLine(lineId, latestPosted, 9500));
        var handler = new CreateAccountCheckpointHandler(
            new StubStatementQueries(account),
            checkpointStore,
            new FixedTimeProvider(checkpointTime));

        var result = await handler.HandleAsync(account.Id, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.NotNull(checkpointStore.Added);
        Assert.Equal(account.Id, result.Value.AccountId);
        Assert.Equal(latestPosted, result.Value.AsOfPostedAt);
        Assert.Equal(lineId, result.Value.LastLineId);
        Assert.Equal(9500, result.Value.BalanceMinor);
        Assert.Equal(checkpointTime, result.Value.CreatedAt);
    }

    [Fact]
    public async Task GetHistoricalBalanceHandler_DefaultsAsOfToUtcNowAndMapsNotFound()
    {
        var accountId = Guid.CreateVersion7(BaseTime);
        var queries = new StubHistoricalBalanceQueries(result: null);
        var now = new DateTimeOffset(2026, 12, 20, 15, 0, 0, TimeSpan.FromHours(4));
        var handler = new GetHistoricalBalanceHandler(queries, new FixedTimeProvider(now));

        var missing = await handler.HandleAsync(accountId, null, CancellationToken.None);

        Assert.False(missing.IsSuccess);
        Assert.Equal("account_not_found", missing.Error.Code);
        Assert.Equal(ErrorKind.NotFound, missing.Error.Kind);
        Assert.Equal(now.ToUniversalTime(), queries.LastAsOfUtc);
        Assert.Equal(TimeSpan.Zero, queries.LastAsOfUtc.Offset);

        var expected = new HistoricalBalanceResponse(accountId, "USD", now.ToUniversalTime(), 12500, Guid.NewGuid(), 2);
        queries.Result = expected;

        var found = await handler.HandleAsync(accountId, now, CancellationToken.None);
        Assert.True(found.IsSuccess);
        Assert.Equal(expected, found.Value);
    }

    private static AccountResponse CreateAccount() =>
        new(
            Guid.Parse("01950000-0000-7000-8000-000000000099"),
            "CASH-USD",
            "Cash USD",
            AccountCategory.Asset,
            "USD",
            9500,
            AccountStatus.Active,
            BaseTime);

    private sealed class StubStatementQueries(AccountResponse? account) : IAccountStatementQueries
    {
        public Task<AccountResponse?> FindAccountAsync(Guid accountId, CancellationToken cancellationToken) =>
            Task.FromResult(account is not null && account.Id == accountId ? account : null);

        public Task<IReadOnlyList<StatementLine>> GetStatementLinesAsync(
            Guid accountId,
            StatementCursor? after,
            int limit,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<StatementLine>>([]);
    }

    private sealed class StubCheckpointStore(LatestAccountLine? latest) : IAccountCheckpointStore
    {
        public AccountCheckpoint? Added { get; private set; }

        public Task<LatestAccountLine?> FindLatestLineAsync(Guid accountId, CancellationToken cancellationToken) =>
            Task.FromResult(latest);

        public Task AddAsync(AccountCheckpoint checkpoint, CancellationToken cancellationToken)
        {
            Added = checkpoint;
            return Task.CompletedTask;
        }
    }

    private sealed class StubHistoricalBalanceQueries(HistoricalBalanceResponse? result) : IHistoricalBalanceQueries
    {
        public HistoricalBalanceResponse? Result { get; set; } = result;
        public DateTimeOffset LastAsOfUtc { get; private set; }

        public Task<HistoricalBalanceResponse?> GetBalanceAsOfAsync(
            Guid accountId,
            DateTimeOffset asOfUtc,
            CancellationToken cancellationToken)
        {
            LastAsOfUtc = asOfUtc;
            return Task.FromResult(Result);
        }
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
