namespace LedgerFlow.Core.Accounts;

public interface IAccountCommandStore
{
    Task<bool> ExistsByCodeAsync(string normalizedCode, CancellationToken cancellationToken);
    Task<IReadOnlyDictionary<Guid, Account>> LockByIdsAsync(IReadOnlyList<Guid> accountIds, CancellationToken cancellationToken);
    Task AddAsync(Account account, CancellationToken cancellationToken);
}
