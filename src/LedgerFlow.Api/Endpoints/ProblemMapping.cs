using LedgerFlow.Core.Common;
using Microsoft.AspNetCore.Http.HttpResults;

namespace LedgerFlow.Api.Endpoints;

internal static class ProblemMapping
{
    public static ProblemHttpResult ToProblem(this DomainError error)
    {
        var (statusCode, title) = error.Kind switch
        {
            ErrorKind.Validation => (StatusCodes.Status400BadRequest, "Validation error"),
            ErrorKind.NotFound => (StatusCodes.Status404NotFound, "Resource not found"),
            ErrorKind.Conflict => (StatusCodes.Status409Conflict, "Conflict"),
            ErrorKind.Frozen => (StatusCodes.Status422UnprocessableEntity, "Account frozen"),
            _ => (StatusCodes.Status400BadRequest, "Request failed"),
        };

        return TypedResults.Problem(
            detail: error.Message,
            statusCode: statusCode,
            title: title,
            extensions: new Dictionary<string, object?>
            {
                ["code"] = error.Code,
            });
    }
}
