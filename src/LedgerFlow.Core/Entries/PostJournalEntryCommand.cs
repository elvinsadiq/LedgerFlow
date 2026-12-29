namespace LedgerFlow.Core.Entries;

public sealed record PostJournalLineCommand(
    Guid AccountId,
    EntryDirection Direction,
    long AmountMinor);

public sealed record PostJournalEntryCommand(
    string IdempotencyKey,
    string Reference,
    string? Description,
    string Currency,
    IReadOnlyList<PostJournalLineCommand> Lines);

public sealed record LedgerLineResponse(
    Guid Id,
    Guid AccountId,
    EntryDirection Direction,
    long AmountMinor,
    long BalanceAfterMinor);

public sealed record JournalEntryResponse(
    Guid Id,
    string IdempotencyKey,
    string Reference,
    string? Description,
    string Currency,
    DateTimeOffset PostedAt,
    IReadOnlyList<LedgerLineResponse> Lines,
    Guid? ReversalOfEntryId = null);

public sealed record PostJournalEntryResult(
    JournalEntryResponse Entry,
    bool IsReplay);

public sealed record ReverseJournalEntryCommand(
    Guid EntryId,
    string IdempotencyKey,
    string? Reason);
