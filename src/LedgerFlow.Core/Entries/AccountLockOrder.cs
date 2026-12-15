namespace LedgerFlow.Core.Entries;

public static class AccountLockOrder
{
    public static Guid[] SortDistinct(IEnumerable<Guid> accountIds) =>
        accountIds
            .Where(id => id != Guid.Empty)
            .Distinct()
            .Order()
            .ToArray();
}
