using LedgerFlow.Core.Accounts;
using LedgerFlow.Core.Common;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LedgerFlow.Infrastructure.Persistence.EfCore;

internal sealed class EfAccountCommandStore(LedgerDbContext dbContext) : IAccountCommandStore
{
    public Task<bool> ExistsByCodeAsync(string normalizedCode, CancellationToken cancellationToken) =>
        dbContext.Accounts.AsNoTracking().AnyAsync(x => x.Code == normalizedCode, cancellationToken);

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
