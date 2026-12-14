namespace LedgerFlow.Core.Accounts;

public interface IAccountCommandStore
{
    Task<bool> ExistsByCodeAsync(string normalizedCode, CancellationToken cancellationToken);
    Task AddAsync(Account account, CancellationToken cancellationToken);
}
