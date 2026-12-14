namespace LedgerFlow.Core.Common;

public enum ErrorKind
{
    Validation = 1,
    NotFound = 2,
    Conflict = 3,
    Frozen = 4,
}

public sealed record DomainError(string Code, string Message, ErrorKind Kind);
