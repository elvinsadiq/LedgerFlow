using LedgerFlow.Core.Accounts;
using LedgerFlow.Core.Common;
using LedgerFlow.Core.Entries;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LedgerFlow.Infrastructure.Persistence.EfCore;

internal sealed class EfAccountCommandStore(LedgerDbContext dbContext) : IAccountCommandStore
{
    public Task<bool> ExistsByCodeAsync(string normalizedCode, CancellationToken cancellationToken) =>
        dbContext.Accounts.AsNoTracking().AnyAsync(x => x.Code == normalizedCode, cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, Account>> LockByIdsAsync(
        IReadOnlyList<Guid> accountIds,
        CancellationToken cancellationToken)
    {
        var orderedIds = AccountLockOrder.SortDistinct(accountIds);
        if (orderedIds.Length == 0)
        {
            return new Dictionary<Guid, Account>();
        }

        // Acquiring row locks in ascending UUID order prevents AB-BA deadlocks across opposite transfers.
        var locked = await dbContext.Accounts
            .FromSqlInterpolated(
                $"SELECT id, code, name, category, currency, balance_minor, status, created_at, xmin FROM accounts WHERE id = ANY({orderedIds}) ORDER BY id FOR UPDATE")
            .ToListAsync(cancellationToken);

        return locked.ToDictionary(x => x.Id);
    }

    public async Task AddAsync(Account account, CancellationToken cancellationToken)
    {
        dbContext.Accounts.Add(account);

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new DuplicateResourceException(account.Code, ex);
        }
    }
}
