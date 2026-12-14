using LedgerFlow.Api.Concurrency;
using LedgerFlow.Core.Accounts;
using Microsoft.AspNetCore.Http.HttpResults;

namespace LedgerFlow.Api.Endpoints;

internal static class AccountEndpoints
{
    public static IEndpointRouteBuilder MapAccountEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/v1/accounts");

        group.MapPost("/", CreateAccountAsync)
            .AddEndpointFilter<WriteConcurrencyEndpointFilter>()
            .WithName("CreateAccount");

        return routes;
    }

    private static async Task<Results<Created<AccountResponse>, ProblemHttpResult>> CreateAccountAsync(
        CreateAccountRequest request,
        CreateAccountHandler handler,
        CancellationToken cancellationToken)
    {
        var command = new CreateAccountCommand(
            request.Code,
            request.Name,
            request.Category,
            request.Currency);

        var result = await handler.HandleAsync(command, cancellationToken);
        if (!result.IsSuccess)
        {
            return result.Error.ToProblem();
        }

        return TypedResults.Created($"/api/v1/accounts/{result.Value.Id}", result.Value);
    }

    internal sealed record CreateAccountRequest(
        string Code,
        string Name,
        AccountCategory Category,
        string Currency);
}
