using LedgerFlow.Core.Accounts;
using LedgerFlow.Core.Common;
using LedgerFlow.Core.Entries;
using Xunit;

namespace LedgerFlow.Tests.Domain;

public sealed class AccountLockOrderTests
{
    [Fact]
    public void SortDistinct_ReturnsIdenticalAscendingOrder_ForOppositeTransfers()
    {
        var first = Guid.Parse("01950000-0000-7000-8000-000000000001");
        var second = Guid.Parse("01950000-0000-7000-8000-000000000002");

        var forward = AccountLockOrder.SortDistinct([first, second]);
        var reverse = AccountLockOrder.SortDistinct([second, first, Guid.Empty, second]);

        Assert.Equal([first, second], forward);
        Assert.Equal(forward, reverse);
    }

    [Fact]
    public async Task PostJournalEntryHandler_LocksAccountsInAscendingOrder_WhenLinesArriveDescending()
    {
        var earlier = new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);
        var later = earlier.AddSeconds(10);

        var lowAccount = Account.Create("CASH-USD", "Cash", AccountCategory.Asset, "USD", earlier).Value;
        var highAccount = Account.Create("REV-USD", "Revenue", AccountCategory.Revenue, "USD", later).Value;
        Assert.True(lowAccount.Id < highAccount.Id);

        var accountStore = new RecordingAccountStore(lowAccount, highAccount);
        var journalStore = new InMemoryJournalStore();
        var handler = new PostJournalEntryHandler(
            accountStore,
            journalStore,
            new PassThroughUnitOfWork(),
            new FixedTimeProvider(later.AddMinutes(1)));

        var command = new PostJournalEntryCommand(
            "idem-lock-order",
            "REF-1",
            null,
            "USD",
            [
                new PostJournalLineCommand(highAccount.Id, EntryDirection.Credit, 2500),
                new PostJournalLineCommand(lowAccount.Id, EntryDirection.Debit, 2500),
            ]);

        var result = await handler.HandleAsync(command, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal([lowAccount.Id, highAccount.Id], accountStore.LastRequestedLockIds);
        Assert.Equal(2500, lowAccount.BalanceMinor);
        Assert.Equal(2500, highAccount.BalanceMinor);
    }

    private sealed class RecordingAccountStore(params Account[] accounts) : IAccountCommandStore
    {
        private readonly Dictionary<Guid, Account> _accounts = accounts.ToDictionary(x => x.Id);

        public Guid[] LastRequestedLockIds { get; private set; } = [];

        public Task<bool> ExistsByCodeAsync(string normalizedCode, CancellationToken cancellationToken) =>
            Task.FromResult(_accounts.Values.Any(x => x.Code == normalizedCode));

        public Task<IReadOnlyDictionary<Guid, Account>> LockByIdsAsync(
            IReadOnlyList<Guid> accountIds,
            CancellationToken cancellationToken)
        {
            LastRequestedLockIds = accountIds.ToArray();
            IReadOnlyDictionary<Guid, Account> matched = _accounts
                .Where(pair => accountIds.Contains(pair.Key))
                .ToDictionary(pair => pair.Key, pair => pair.Value);

            return Task.FromResult(matched);
        }

        public Task AddAsync(Account account, CancellationToken cancellationToken)
        {
            _accounts[account.Id] = account;
            return Task.CompletedTask;
        }
    }

    private sealed class InMemoryJournalStore : IJournalCommandStore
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

    private sealed class PassThroughUnitOfWork : IUnitOfWork
    {
        public Task<Result<T>> ExecuteInTransactionAsync<T>(
            Func<CancellationToken, Task<Result<T>>> operation,
            CancellationToken cancellationToken) =>
            operation(cancellationToken);
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
