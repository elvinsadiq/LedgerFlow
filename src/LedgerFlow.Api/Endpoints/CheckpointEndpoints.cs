using LedgerFlow.Api.Concurrency;
using LedgerFlow.Core.Checkpoints;
using Microsoft.AspNetCore.Http.HttpResults;

namespace LedgerFlow.Api.Endpoints;

internal static class CheckpointEndpoints
{
    public static IEndpointRouteBuilder MapCheckpointEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/v1/accounts");

        group.MapPost("/{id:guid}/checkpoints", CreateCheckpointAsync)
            .AddEndpointFilter<WriteConcurrencyEndpointFilter>()
            .WithName("CreateAccountCheckpoint");

        group.MapGet("/{id:guid}/balance", GetHistoricalBalanceAsync)
            .WithName("GetHistoricalAccountBalance");

        return routes;
    }

    private static async Task<Results<Created<CheckpointResponse>, ProblemHttpResult>> CreateCheckpointAsync(
        Guid id,
        CreateAccountCheckpointHandler handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(id, cancellationToken);
        if (!result.IsSuccess)
        {
            return result.Error.ToProblem();
        }

        return TypedResults.Created($"/api/v1/accounts/{id}/checkpoints/{result.Value.Id}", result.Value);
    }

    private static async Task<Results<Ok<HistoricalBalanceResponse>, ProblemHttpResult>> GetHistoricalBalanceAsync(
        Guid id,
        DateTimeOffset? asOf,
        GetHistoricalBalanceHandler handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(id, asOf, cancellationToken);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.Error.ToProblem();
    }
}
