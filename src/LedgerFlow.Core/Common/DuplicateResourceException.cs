namespace LedgerFlow.Core.Common;

public sealed class DuplicateResourceException(string resourceCode, Exception innerException)
    : Exception($"Duplicate resource conflict for '{resourceCode}'.", innerException)
{
    public string ResourceCode { get; } = resourceCode;
}
