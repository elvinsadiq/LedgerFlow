using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using LedgerFlow.Core.Accounts;
using LedgerFlow.Core.Common;

namespace LedgerFlow.Core.Entries;

public sealed class JournalEntry
{
    private readonly List<LedgerLine> _lines = [];

    private JournalEntry()
    {
        IdempotencyKey = string.Empty;
        Reference = string.Empty;
        Currency = string.Empty;
        PayloadHash = string.Empty;
    }

    private JournalEntry(
        Guid id,
        string idempotencyKey,
        string reference,
        string? description,
        string currency,
        DateTimeOffset postedAt,
        string payloadHash,
        IEnumerable<LedgerLine> lines,
        Guid? reversalOfEntryId = null)
    {
        Id = id;
        IdempotencyKey = idempotencyKey;
        Reference = reference;
        Description = description;
        Currency = currency;
        PostedAt = postedAt;
        PayloadHash = payloadHash;
        ReversalOfEntryId = reversalOfEntryId;
        _lines.AddRange(lines);
    }

    public Guid Id { get; private set; }
    public string IdempotencyKey { get; private set; }
    public string Reference { get; private set; }
    public string? Description { get; private set; }
    public string Currency { get; private set; }
    public DateTimeOffset PostedAt { get; private set; }
    public string PayloadHash { get; private set; }
    public Guid? ReversalOfEntryId { get; private set; }
    public IReadOnlyList<LedgerLine> Lines => _lines;

    public static Result<JournalEntry> Create(
        string idempotencyKey,
        string reference,
        string? description,
        string currency,
        IReadOnlyList<PostJournalLineCommand> requestedLines,
        DateTimeOffset nowUtc)
    {
        var trimmedKey = idempotencyKey?.Trim() ?? string.Empty;
        if (trimmedKey.Length is < 1 or > 128)
        {
            return Result<JournalEntry>.Failure(new DomainError(
                "invalid_idempotency_key",
                "Idempotency-Key must be between 1 and 128 characters.",
                ErrorKind.Validation));
        }

        var trimmedRef = reference?.Trim() ?? string.Empty;
        if (trimmedRef.Length is < 1 or > 128)
        {
            return Result<JournalEntry>.Failure(new DomainError(
                "invalid_reference",
                "Entry reference must be between 1 and 128 characters.",
                ErrorKind.Validation));
        }

        var trimmedDescription = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        if (trimmedDescription is not null && trimmedDescription.Length > 500)
        {
            return Result<JournalEntry>.Failure(new DomainError(
                "invalid_description",
                "Description cannot exceed 500 characters.",
                ErrorKind.Validation));
        }

        var normalizedCurrency = currency?.Trim().ToUpperInvariant() ?? string.Empty;
        if (!IsValidCurrency(normalizedCurrency))
        {
            return Result<JournalEntry>.Failure(new DomainError(
                "invalid_currency",
                "Currency must be a 3-letter uppercase ISO-4217 code.",
                ErrorKind.Validation));
        }

        if (requestedLines is null || requestedLines.Count < 2 || requestedLines.Count > 100)
        {
            return Result<JournalEntry>.Failure(new DomainError(
                "invalid_line_count",
                "A journal entry must contain between 2 and 100 lines.",
                ErrorKind.Validation));
        }

        long totalDebits = 0;
        long totalCredits = 0;
        var distinctAccounts = new HashSet<Guid>();
        var entryId = Guid.CreateVersion7(nowUtc);
        var builtLines = new List<LedgerLine>(requestedLines.Count);

        foreach (var line in requestedLines)
        {
            if (line.AccountId == Guid.Empty)
            {
                return Result<JournalEntry>.Failure(new DomainError(
                    "invalid_account_id",
                    "AccountId must be a non-empty UUID.",
                    ErrorKind.Validation));
            }

            if (!Enum.IsDefined(line.Direction))
            {
                return Result<JournalEntry>.Failure(new DomainError(
                    "invalid_direction",
                    "Line direction must be 'debit' or 'credit'.",
                    ErrorKind.Validation));
            }

            if (line.AmountMinor <= 0)
            {
                return Result<JournalEntry>.Failure(new DomainError(
                    "invalid_amount",
                    "Line amount_minor must be strictly positive.",
                    ErrorKind.Validation));
            }

            try
            {
                checked
                {
                    if (line.Direction == EntryDirection.Debit)
                    {
                        totalDebits += line.AmountMinor;
                    }
                    else
                    {
                        totalCredits += line.AmountMinor;
                    }
                }
            }
            catch (OverflowException)
            {
                return Result<JournalEntry>.Failure(new DomainError(
                    "amount_overflow",
                    "Total entry amount exceeds 64-bit minor-unit limits.",
                    ErrorKind.Validation));
            }

            distinctAccounts.Add(line.AccountId);
            builtLines.Add(new LedgerLine(
                Guid.CreateVersion7(nowUtc),
                entryId,
                line.AccountId,
                line.Direction,
                line.AmountMinor,
                nowUtc));
        }

        if (distinctAccounts.Count < 2)
        {
            return Result<JournalEntry>.Failure(new DomainError(
                "insufficient_distinct_accounts",
                "A journal entry must reference at least 2 distinct accounts.",
                ErrorKind.Validation));
        }

        if (totalDebits != totalCredits || totalDebits <= 0)
        {
            return Result<JournalEntry>.Failure(new DomainError(
                "unbalanced_entry",
                $"Entry debits ({totalDebits}) must equal credits ({totalCredits}).",
                ErrorKind.Validation));
        }

        var payloadHash = ComputePayloadHash(normalizedCurrency, trimmedRef, trimmedDescription, builtLines);

        return Result<JournalEntry>.Success(new JournalEntry(
            entryId,
            trimmedKey,
            trimmedRef,
            trimmedDescription,
            normalizedCurrency,
            nowUtc,
            payloadHash,
            builtLines));
    }

    public static Result<JournalEntry> CreateReversal(
        JournalEntry original,
        string idempotencyKey,
        string? reason,
        DateTimeOffset nowUtc)
    {
        if (original.ReversalOfEntryId is not null)
        {
            return Result<JournalEntry>.Failure(new DomainError(
                "cannot_reverse_reversal",
                $"Journal entry '{original.Id}' is already a reversal.",
                ErrorKind.Conflict));
        }

        var trimmedKey = idempotencyKey?.Trim() ?? string.Empty;
        if (trimmedKey.Length is < 1 or > 128)
        {
            return Result<JournalEntry>.Failure(new DomainError(
                "invalid_idempotency_key",
                "Idempotency-Key must be between 1 and 128 characters.",
                ErrorKind.Validation));
        }

        var description = string.IsNullOrWhiteSpace(reason)
            ? $"Reversal of {original.Reference}"
            : reason.Trim();
        if (description.Length > 500)
        {
            return Result<JournalEntry>.Failure(new DomainError(
                "invalid_description",
                "Description cannot exceed 500 characters.",
                ErrorKind.Validation));
        }

        var reference = $"REV-{original.Reference}";
        if (reference.Length > 128)
        {
            reference = reference[..128];
        }

        var entryId = Guid.CreateVersion7(nowUtc);
        var builtLines = new List<LedgerLine>(original.Lines.Count);
        foreach (var line in original.Lines)
        {
            var flipped = line.Direction == EntryDirection.Debit
                ? EntryDirection.Credit
                : EntryDirection.Debit;

            builtLines.Add(new LedgerLine(
                Guid.CreateVersion7(nowUtc),
                entryId,
                line.AccountId,
                flipped,
                line.AmountMinor,
                nowUtc));
        }

        var payloadHash = ComputePayloadHash(original.Currency, reference, description, builtLines, original.Id);

        return Result<JournalEntry>.Success(new JournalEntry(
            entryId,
            trimmedKey,
            reference,
            description,
            original.Currency,
            nowUtc,
            payloadHash,
            builtLines,
            original.Id));
    }

    public Result<bool> ApplyToAccounts(IReadOnlyDictionary<Guid, Account> lockedAccounts)
    {
        foreach (var line in _lines)
        {
            if (!lockedAccounts.TryGetValue(line.AccountId, out var account))
            {
                return Result<bool>.Failure(new DomainError(
                    "account_not_found",
                    $"Account '{line.AccountId}' was not found.",
                    ErrorKind.NotFound));
            }

            var applied = account.ApplyLeg(line.Direction, line.AmountMinor, Currency);
            if (!applied.IsSuccess)
            {
                return Result<bool>.Failure(applied.Error);
            }

            line.SetBalanceAfter(applied.Value);
        }

        return Result<bool>.Success(true);
    }

    private static string ComputePayloadHash(
        string currency,
        string reference,
        string? description,
        IReadOnlyList<LedgerLine> lines,
        Guid? reversalOfEntryId = null)
    {
        var sb = new StringBuilder();
        if (reversalOfEntryId is not null)
        {
            sb.Append(reversalOfEntryId.Value.ToString("N")).Append('|');
        }

        sb.Append(currency).Append('|')
          .Append(reference).Append('|')
          .Append(description ?? string.Empty);

        foreach (var line in lines)
        {
            sb.Append('\n')
              .Append(line.AccountId.ToString("N")).Append(':')
              .Append((int)line.Direction).Append(':')
              .Append(line.AmountMinor.ToString(CultureInfo.InvariantCulture));
        }

        var hashBytes = SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString()));
        return Convert.ToHexStringLower(hashBytes);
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
