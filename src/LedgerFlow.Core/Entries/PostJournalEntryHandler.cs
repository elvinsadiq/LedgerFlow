using LedgerFlow.Core.Accounts;
using LedgerFlow.Core.Common;

namespace LedgerFlow.Core.Entries;

public sealed class PostJournalEntryHandler(
    IAccountCommandStore accountStore,
    IJournalCommandStore journalStore,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider)
{
    public async Task<Result<PostJournalEntryResult>> HandleAsync(
        PostJournalEntryCommand command,
        CancellationToken cancellationToken)
    {
        var draftResult = JournalEntry.Create(
            command.IdempotencyKey,
            command.Reference,
            command.Description,
            command.Currency,
            command.Lines,
            timeProvider.GetUtcNow());

        if (!draftResult.IsSuccess)
        {
            return Result<PostJournalEntryResult>.Failure(draftResult.Error);
        }

        var draft = draftResult.Value;

        var existing = await journalStore.FindByIdempotencyKeyAsync(draft.IdempotencyKey, cancellationToken);
        if (existing is not null)
        {
            return ResolveExisting(existing, draft.PayloadHash);
        }

        var accountIds = AccountLockOrder.SortDistinct(draft.Lines.Select(x => x.AccountId));

        try
        {
            return await unitOfWork.ExecuteInTransactionAsync(async txCt =>
            {
                var lockedAccounts = await accountStore.LockByIdsAsync(accountIds, txCt);
                var applied = draft.ApplyToAccounts(lockedAccounts);
                if (!applied.IsSuccess)
                {
                    return Result<PostJournalEntryResult>.Failure(applied.Error);
                }

                await journalStore.AddAsync(draft, txCt);
                return Result<PostJournalEntryResult>.Success(new PostJournalEntryResult(MapResponse(draft), IsReplay: false));
            }, cancellationToken);
        }
        catch (DuplicateResourceException)
        {
            var concurrent = await journalStore.FindByIdempotencyKeyAsync(draft.IdempotencyKey, cancellationToken);
            if (concurrent is not null)
            {
                return ResolveExisting(concurrent, draft.PayloadHash);
            }

            throw;
        }
    }

    private static Result<PostJournalEntryResult> ResolveExisting(JournalEntry existing, string payloadHash)
    {
        if (!string.Equals(existing.PayloadHash, payloadHash, StringComparison.Ordinal))
        {
            return Result<PostJournalEntryResult>.Failure(new DomainError(
                "idempotency_key_conflict",
                $"Idempotency-Key '{existing.IdempotencyKey}' was already used with a different payload.",
                ErrorKind.Conflict));
        }

        return Result<PostJournalEntryResult>.Success(new PostJournalEntryResult(MapResponse(existing), IsReplay: true));
    }

    internal static JournalEntryResponse MapResponse(JournalEntry entry) =>
        new(
            entry.Id,
            entry.IdempotencyKey,
            entry.Reference,
            entry.Description,
            entry.Currency,
            entry.PostedAt,
            entry.Lines.Select(line => new LedgerLineResponse(
                line.Id,
                line.AccountId,
                line.Direction,
                line.AmountMinor,
                line.BalanceAfterMinor)).ToArray(),
            entry.ReversalOfEntryId);
}
