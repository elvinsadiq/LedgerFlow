using LedgerFlow.Core.Accounts;
using LedgerFlow.Core.Common;
using LedgerFlow.Core.Entries;
using Xunit;

namespace LedgerFlow.Tests.Domain;

public sealed class DoubleEntryInvariantsTests
{
    private static readonly DateTimeOffset BaseTime = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void JournalEntry_Create_RejectsUnbalancedDebitsAndCredits()
    {
        var a = Guid.CreateVersion7(BaseTime);
        var b = Guid.CreateVersion7(BaseTime.AddMilliseconds(1));

        var result = JournalEntry.Create(
            "key-unbalanced",
            "INV-1",
            null,
            "USD",
            [
                new PostJournalLineCommand(a, EntryDirection.Debit, 1000),
                new PostJournalLineCommand(b, EntryDirection.Credit, 999),
            ],
            BaseTime);

        Assert.False(result.IsSuccess);
        Assert.Equal("unbalanced_entry", result.Error.Code);
        Assert.Equal(ErrorKind.Validation, result.Error.Kind);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-500)]
    public void JournalEntry_Create_RejectsNonPositiveAmount(long amount)
    {
        var a = Guid.CreateVersion7(BaseTime);
        var b = Guid.CreateVersion7(BaseTime.AddMilliseconds(1));

        var result = JournalEntry.Create(
            "key-nonpos",
            "INV-2",
            null,
            "USD",
            [
                new PostJournalLineCommand(a, EntryDirection.Debit, amount),
                new PostJournalLineCommand(b, EntryDirection.Credit, amount),
            ],
            BaseTime);

        Assert.False(result.IsSuccess);
        Assert.Equal("invalid_amount", result.Error.Code);
    }

    [Fact]
    public void JournalEntry_Create_RejectsSingleAccountSelfTransfer()
    {
        var accountId = Guid.CreateVersion7(BaseTime);

        var result = JournalEntry.Create(
            "key-self",
            "INV-3",
            null,
            "USD",
            [
                new PostJournalLineCommand(accountId, EntryDirection.Debit, 500),
                new PostJournalLineCommand(accountId, EntryDirection.Credit, 500),
            ],
            BaseTime);

        Assert.False(result.IsSuccess);
        Assert.Equal("insufficient_distinct_accounts", result.Error.Code);
    }

    [Fact]
    public void JournalEntry_Create_RejectsOverflowingTotals()
    {
        var a = Guid.CreateVersion7(BaseTime);
        var b = Guid.CreateVersion7(BaseTime.AddMilliseconds(1));
        var c = Guid.CreateVersion7(BaseTime.AddMilliseconds(2));

        var result = JournalEntry.Create(
            "key-overflow",
            "INV-4",
            null,
            "USD",
            [
                new PostJournalLineCommand(a, EntryDirection.Debit, long.MaxValue),
                new PostJournalLineCommand(b, EntryDirection.Debit, 1),
                new PostJournalLineCommand(c, EntryDirection.Credit, long.MaxValue),
            ],
            BaseTime);

        Assert.False(result.IsSuccess);
        Assert.Equal("amount_overflow", result.Error.Code);
    }

    [Theory]
    [InlineData(AccountCategory.Asset, EntryDirection.Debit, 500)]
    [InlineData(AccountCategory.Asset, EntryDirection.Credit, -500)]
    [InlineData(AccountCategory.Expense, EntryDirection.Debit, 500)]
    [InlineData(AccountCategory.Expense, EntryDirection.Credit, -500)]
    [InlineData(AccountCategory.Liability, EntryDirection.Credit, 500)]
    [InlineData(AccountCategory.Liability, EntryDirection.Debit, -500)]
    [InlineData(AccountCategory.Equity, EntryDirection.Credit, 500)]
    [InlineData(AccountCategory.Revenue, EntryDirection.Credit, 500)]
    public void Account_ApplyLeg_FollowsNormalBalanceRules(
        AccountCategory category,
        EntryDirection direction,
        long expectedBalance)
    {
        var account = Account.Create("ACCT-1", "Test Account", category, "USD", BaseTime).Value;

        var applied = account.ApplyLeg(direction, 500, "USD");

        Assert.True(applied.IsSuccess);
        Assert.Equal(expectedBalance, applied.Value);
        Assert.Equal(expectedBalance, account.BalanceMinor);
    }

    [Fact]
    public void Account_ApplyLeg_RejectsFrozenAccountAndCurrencyMismatch()
    {
        var account = Account.Create("CASH-EUR", "Euro Cash", AccountCategory.Asset, "EUR", BaseTime).Value;

        var mismatch = account.ApplyLeg(EntryDirection.Debit, 100, "USD");
        Assert.False(mismatch.IsSuccess);
        Assert.Equal("currency_mismatch", mismatch.Error.Code);

        Assert.True(account.Freeze().IsSuccess);
        var frozen = account.ApplyLeg(EntryDirection.Debit, 100, "EUR");
        Assert.False(frozen.IsSuccess);
        Assert.Equal("account_frozen", frozen.Error.Code);
        Assert.Equal(ErrorKind.Frozen, frozen.Error.Kind);
    }

    [Fact]
    public async Task PostJournalEntryHandler_ReplaysMatchingKey_AndRejectsPayloadConflict()
    {
        var cash = Account.Create("CASH-USD", "Cash", AccountCategory.Asset, "USD", BaseTime).Value;
        var revenue = Account.Create("REV-USD", "Revenue", AccountCategory.Revenue, "USD", BaseTime.AddSeconds(1)).Value;

        var accountStore = new StubAccountStore(cash, revenue);
        var journalStore = new StubJournalStore();
        var unitOfWork = new CountingUnitOfWork();
        var handler = new PostJournalEntryHandler(
            accountStore,
            journalStore,
            unitOfWork,
            new StubTimeProvider(BaseTime.AddMinutes(1)));

        var firstCommand = new PostJournalEntryCommand(
            "idem-1",
            "ORDER-42",
            "Payment",
            "USD",
            [
                new PostJournalLineCommand(cash.Id, EntryDirection.Debit, 1200),
                new PostJournalLineCommand(revenue.Id, EntryDirection.Credit, 1200),
            ]);

        var first = await handler.HandleAsync(firstCommand, CancellationToken.None);
        Assert.True(first.IsSuccess);
        Assert.False(first.Value.IsReplay);
        Assert.Equal(1, unitOfWork.TransactionsStarted);

        var replay = await handler.HandleAsync(firstCommand, CancellationToken.None);
        Assert.True(replay.IsSuccess);
        Assert.True(replay.Value.IsReplay);
        Assert.Equal(first.Value.Entry.Id, replay.Value.Entry.Id);
        Assert.Equal(1, unitOfWork.TransactionsStarted);

        var conflictingCommand = firstCommand with
        {
            Lines =
            [
                new PostJournalLineCommand(cash.Id, EntryDirection.Debit, 1300),
                new PostJournalLineCommand(revenue.Id, EntryDirection.Credit, 1300),
            ],
        };

        var conflict = await handler.HandleAsync(conflictingCommand, CancellationToken.None);
        Assert.False(conflict.IsSuccess);
        Assert.Equal("idempotency_key_conflict", conflict.Error.Code);
        Assert.Equal(ErrorKind.Conflict, conflict.Error.Kind);
    }

    private sealed class StubAccountStore(params Account[] accounts) : IAccountCommandStore
    {
        private readonly Dictionary<Guid, Account> _accounts = accounts.ToDictionary(x => x.Id);

        public Task<bool> ExistsByCodeAsync(string normalizedCode, CancellationToken cancellationToken) =>
            Task.FromResult(false);

        public Task<IReadOnlyDictionary<Guid, Account>> LockByIdsAsync(
            IReadOnlyList<Guid> accountIds,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<Guid, Account>>(_accounts);

        public Task AddAsync(Account account, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class StubJournalStore : IJournalCommandStore
    {
        private readonly Dictionary<string, JournalEntry> _entries = [];

        public Task<JournalEntry?> FindByIdempotencyKeyAsync(string idempotencyKey, CancellationToken cancellationToken) =>
            Task.FromResult(_entries.GetValueOrDefault(idempotencyKey));

        public Task AddAsync(JournalEntry entry, CancellationToken cancellationToken)
        {
            _entries[entry.IdempotencyKey] = entry;
            return Task.CompletedTask;
        }
    }

    private sealed class CountingUnitOfWork : IUnitOfWork
    {
        public int TransactionsStarted { get; private set; }

        public Task<Result<T>> ExecuteInTransactionAsync<T>(
            Func<CancellationToken, Task<Result<T>>> operation,
            CancellationToken cancellationToken)
        {
            TransactionsStarted++;
            return operation(cancellationToken);
        }
    }

    private sealed class StubTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
