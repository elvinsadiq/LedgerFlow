using LedgerFlow.Core.Common;

namespace LedgerFlow.Core.Accounts;

public sealed class CreateAccountHandler(
    IAccountCommandStore store,
    TimeProvider timeProvider)
{
    public async Task<Result<AccountResponse>> HandleAsync(
        CreateAccountCommand command,
        CancellationToken cancellationToken)
    {
        var created = Account.Create(
            command.Code,
            command.Name,
            command.Category,
            command.Currency,
            timeProvider.GetUtcNow());

        if (!created.IsSuccess)
        {
            return Result<AccountResponse>.Failure(created.Error);
        }

        var account = created.Value;
        if (await store.ExistsByCodeAsync(account.Code, cancellationToken))
        {
            return Result<AccountResponse>.Failure(AccountCodeConflict(account.Code));
        }

        try
        {
            await store.AddAsync(account, cancellationToken);
        }
        catch (DuplicateResourceException)
        {
            return Result<AccountResponse>.Failure(AccountCodeConflict(account.Code));
        }

        return Result<AccountResponse>.Success(new AccountResponse(
            account.Id,
            account.Code,
            account.Name,
            account.Category,
            account.Currency,
            account.BalanceMinor,
            account.Status,
            account.CreatedAt));
    }

    private static DomainError AccountCodeConflict(string code) =>
        new("account_code_exists", $"Account code '{code}' already exists.", ErrorKind.Conflict);
}
