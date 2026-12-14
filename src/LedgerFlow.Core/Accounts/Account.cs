using LedgerFlow.Core.Common;
using LedgerFlow.Core.Entries;

namespace LedgerFlow.Core.Accounts;

public sealed class Account
{
    private Account()
    {
        Code = string.Empty;
        Name = string.Empty;
        Currency = string.Empty;
    }

    private Account(
        Guid id,
        string code,
        string name,
        AccountCategory category,
        string currency,
        DateTimeOffset createdAt)
    {
        Id = id;
        Code = code;
        Name = name;
        Category = category;
        Currency = currency;
        BalanceMinor = 0;
        Status = AccountStatus.Active;
        CreatedAt = createdAt;
    }

    public Guid Id { get; private set; }
    public string Code { get; private set; }
    public string Name { get; private set; }
    public AccountCategory Category { get; private set; }
    public string Currency { get; private set; }
    public long BalanceMinor { get; private set; }
    public AccountStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public uint Version { get; private set; }

    public bool IsDebitNormal => Category is AccountCategory.Asset or AccountCategory.Expense;

    public static Result<Account> Create(
        string code,
        string name,
        AccountCategory category,
        string currency,
        DateTimeOffset nowUtc)
    {
        var normalizedCode = code?.Trim().ToUpperInvariant() ?? string.Empty;
        if (!IsValidCode(normalizedCode))
        {
            return Result<Account>.Failure(new DomainError(
                "invalid_account_code",
                "Account code must be 3 to 32 characters using A-Z, 0-9, '_' or '-'.",
                ErrorKind.Validation));
        }

        var trimmedName = name?.Trim() ?? string.Empty;
        if (trimmedName.Length is < 1 or > 120)
        {
            return Result<Account>.Failure(new DomainError(
                "invalid_account_name",
                "Account name must be between 1 and 120 characters.",
                ErrorKind.Validation));
        }

        if (!Enum.IsDefined(category))
        {
            return Result<Account>.Failure(new DomainError(
                "invalid_account_category",
                "Account category is not valid.",
                ErrorKind.Validation));
        }

        var normalizedCurrency = currency?.Trim().ToUpperInvariant() ?? string.Empty;
        if (!IsValidCurrency(normalizedCurrency))
        {
            return Result<Account>.Failure(new DomainError(
                "invalid_currency",
                "Currency must be a 3-letter uppercase ISO-4217 code.",
                ErrorKind.Validation));
        }

        return Result<Account>.Success(new Account(
            Guid.CreateVersion7(nowUtc),
            normalizedCode,
            trimmedName,
            category,
            normalizedCurrency,
            nowUtc));
    }

    public Result<bool> Freeze()
    {
        if (Status == AccountStatus.Frozen)
        {
            return Result<bool>.Failure(new DomainError(
                "account_already_frozen",
                $"Account '{Code}' is already frozen.",
                ErrorKind.Conflict));
        }

        Status = AccountStatus.Frozen;
        return Result<bool>.Success(true);
    }

    public Result<long> ApplyLeg(EntryDirection direction, long amountMinor, string entryCurrency)
    {
        if (Status == AccountStatus.Frozen)
        {
            return Result<long>.Failure(new DomainError(
                "account_frozen",
                $"Account '{Code}' is frozen.",
                ErrorKind.Frozen));
        }

        if (!string.Equals(Currency, entryCurrency, StringComparison.Ordinal))
        {
            return Result<long>.Failure(new DomainError(
                "currency_mismatch",
                $"Account '{Code}' currency '{Currency}' does not match entry currency '{entryCurrency}'.",
                ErrorKind.Validation));
        }

        if (amountMinor <= 0)
        {
            return Result<long>.Failure(new DomainError(
                "invalid_amount",
                "Leg amount must be strictly positive.",
                ErrorKind.Validation));
        }

        var delta = (IsDebitNormal == (direction == EntryDirection.Debit))
            ? amountMinor
            : -amountMinor;

        try
        {
            checked
            {
                BalanceMinor += delta;
            }
        }
        catch (OverflowException)
        {
            return Result<long>.Failure(new DomainError(
                "balance_overflow",
                $"Posting to account '{Code}' would overflow 64-bit minor-unit balance.",
                ErrorKind.Validation));
        }

        return Result<long>.Success(BalanceMinor);
    }

    private static bool IsValidCode(string code)
    {
        if (code.Length is < 3 or > 32)
        {
            return false;
        }

        foreach (var ch in code)
        {
            var valid = (ch is >= 'A' and <= 'Z') || (ch is >= '0' and <= '9') || ch is '_' or '-';
            if (!valid)
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsValidCurrency(string currency)
    {
        if (currency.Length != 3)
        {
            return false;
        }

        foreach (var ch in currency)
        {
            if (ch is < 'A' or > 'Z')
            {
                return false;
            }
        }

        return true;
    }
}
