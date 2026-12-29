using LedgerFlow.Core.Accounts;
using LedgerFlow.Core.Common;

namespace LedgerFlow.Core.Entries;

public sealed class ReverseJournalEntryHandler(
    IAccountCommandStore accountStore,
    IJournalCommandStore journalStore,
    IJournalReversalStore reversalStore,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider)
{
    public async Task<Result<PostJournalEntryResult>> HandleAsync(
        ReverseJournalEntryCommand command,
        CancellationToken cancellationToken)
    {
        var original = await reversalStore.FindEntryByIdAsync(command.EntryId, cancellationToken);
        if (original is null)
        {
            return Result<PostJournalEntryResult>.Failure(new DomainError(
                "entry_not_found",
                $"Journal entry '{command.EntryId}' was not found.",
                ErrorKind.NotFound));
        }

        var draftResult = JournalEntry.CreateReversal(
            original,
            command.IdempotencyKey,
            command.Reason,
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

        if (await reversalStore.ExistsReversalOfAsync(original.Id, cancellationToken))
        {
            return AlreadyReversed(original.Id);
        }

        var accountIds = AccountLockOrder.SortDistinct(draft.Lines.Select(x => x.AccountId));

        try
        {
            return await unitOfWork.ExecuteInTransactionAsync(async txCt =>
            {
                var lockedAccounts = await accountStore.LockByIdsAsync(accountIds, txCt);
                if (await reversalStore.ExistsReversalOfAsync(original.Id, txCt))
                {
                    return AlreadyReversed(original.Id);
                }

                var applied = draft.ApplyToAccounts(lockedAccounts);
                if (!applied.IsSuccess)
                {
                    return Result<PostJournalEntryResult>.Failure(applied.Error);
                }

                await journalStore.AddAsync(draft, txCt);
                return Result<PostJournalEntryResult>.Success(
                    new PostJournalEntryResult(PostJournalEntryHandler.MapResponse(draft), IsReplay: false));
            }, cancellationToken);
        }
        catch (DuplicateResourceException)
        {
            var concurrent = await journalStore.FindByIdempotencyKeyAsync(draft.IdempotencyKey, cancellationToken);
            if (concurrent is not null)
            {
                return ResolveExisting(concurrent, draft.PayloadHash);
            }

            if (await reversalStore.ExistsReversalOfAsync(original.Id, cancellationToken))
            {
                return AlreadyReversed(original.Id);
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

        return Result<PostJournalEntryResult>.Success(
            new PostJournalEntryResult(PostJournalEntryHandler.MapResponse(existing), IsReplay: true));
    }

    private static Result<PostJournalEntryResult> AlreadyReversed(Guid originalEntryId) =>
        Result<PostJournalEntryResult>.Failure(new DomainError(
            "entry_already_reversed",
            $"Journal entry '{originalEntryId}' has already been reversed.",
            ErrorKind.Conflict));
}
