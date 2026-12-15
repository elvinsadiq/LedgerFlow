using LedgerFlow.Core.Accounts;
using LedgerFlow.Core.Common;
using LedgerFlow.Core.Statements;
using Microsoft.AspNetCore.Http.HttpResults;

namespace LedgerFlow.Api.Endpoints;

internal static class StatementEndpoints
{
    public static IEndpointRouteBuilder MapStatementEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/v1/accounts");

        group.MapGet("/{id:guid}", GetAccountAsync).WithName("GetAccount");
        group.MapGet("/{id:guid}/statement", GetStatementAsync).WithName("GetAccountStatement");

        return routes;
    }

    private static async Task<Results<Ok<AccountResponse>, ProblemHttpResult>> GetAccountAsync(
        Guid id,
        IAccountStatementQueries queries,
        CancellationToken cancellationToken)
    {
        var account = await queries.FindAccountAsync(id, cancellationToken);
        if (account is null)
        {
            return new DomainError(
                "account_not_found",
                $"Account '{id}' was not found.",
                ErrorKind.NotFound).ToProblem();
        }

        return TypedResults.Ok(account);
    }

    private static async Task<Results<Ok<StatementPage>, ProblemHttpResult>> GetStatementAsync(
        Guid id,
        string? cursor,
        int? limit,
        GetAccountStatementHandler handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(id, cursor, limit, cancellationToken);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.Error.ToProblem();
    }
}
