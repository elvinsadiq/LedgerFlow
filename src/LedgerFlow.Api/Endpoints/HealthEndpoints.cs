using Microsoft.AspNetCore.Http.HttpResults;
using Npgsql;

namespace LedgerFlow.Api.Endpoints;

internal static class HealthEndpoints
{
    public static IEndpointRouteBuilder MapHealthEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/health");

        group.MapGet("/live", () => TypedResults.Ok(new HealthStatusResponse("live")))
            .WithName("HealthLive");

        group.MapGet("/ready", CheckReadinessAsync)
            .WithName("HealthReady");

        return routes;
    }

    private static async Task<Results<Ok<HealthStatusResponse>, ProblemHttpResult>> CheckReadinessAsync(
        NpgsqlDataSource dataSource,
        CancellationToken cancellationToken)
    {
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(3));

        try
        {
            await using var command = dataSource.CreateCommand("SELECT 1");
            await command.ExecuteScalarAsync(timeoutCts.Token);
            return TypedResults.Ok(new HealthStatusResponse("ready"));
        }
        catch (Exception ex) when (ex is NpgsqlException or OperationCanceledException or TimeoutException)
        {
            return TypedResults.Problem(
                detail: "Database readiness probe failed.",
                statusCode: StatusCodes.Status503ServiceUnavailable,
                title: "Service unavailable");
        }
    }

    internal sealed record HealthStatusResponse(string Status);
}
