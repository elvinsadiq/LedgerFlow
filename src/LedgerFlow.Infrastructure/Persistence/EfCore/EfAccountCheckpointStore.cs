using LedgerFlow.Core.Checkpoints;
using Microsoft.EntityFrameworkCore;

namespace LedgerFlow.Infrastructure.Persistence.EfCore;

internal sealed class EfAccountCheckpointStore(LedgerDbContext dbContext) : IAccountCheckpointStore
{
    public Task<LatestAccountLine?> FindLatestLineAsync(Guid accountId, CancellationToken cancellationToken) =>
        dbContext.LedgerLines
            .AsNoTracking()
            .Where(x => x.AccountId == accountId)
            .OrderByDescending(x => x.PostedAt)
            .ThenByDescending(x => x.Id)
            .Select(x => new LatestAccountLine(x.Id, x.PostedAt, x.BalanceAfterMinor))
            .FirstOrDefaultAsync(cancellationToken);

    public async Task AddAsync(AccountCheckpoint checkpoint, CancellationToken cancellationToken)
    {
        dbContext.AccountCheckpoints.Add(checkpoint);
        await dbContext.SaveChangesAsync(cancellationToken);
    }
}
