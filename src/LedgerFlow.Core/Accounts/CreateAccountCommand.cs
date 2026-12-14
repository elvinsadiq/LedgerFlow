namespace LedgerFlow.Core.Accounts;

public sealed record CreateAccountCommand(
    string Code,
    string Name,
    AccountCategory Category,
    string Currency);

public sealed record AccountResponse(
    Guid Id,
    string Code,
    string Name,
    AccountCategory Category,
    string Currency,
    long BalanceMinor,
    AccountStatus Status,
    DateTimeOffset CreatedAt);
