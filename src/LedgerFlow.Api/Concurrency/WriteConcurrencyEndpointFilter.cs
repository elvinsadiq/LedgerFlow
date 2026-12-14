namespace LedgerFlow.Api.Concurrency;

internal sealed class WriteConcurrencyEndpointFilter(WriteConcurrencyGate gate) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(
        EndpointFilterInvocationContext context,
        EndpointFilterDelegate next)
    {
        var acquired = await gate.TryAcquireAsync(context.HttpContext.RequestAborted);
        if (!acquired)
        {
            context.HttpContext.Response.Headers.RetryAfter = "1";
            return TypedResults.Problem(
                detail: "Write concurrency limit reached. Retry shortly.",
                statusCode: StatusCodes.Status429TooManyRequests,
                title: "Too many concurrent writes",
                extensions: new Dictionary<string, object?>
                {
                    ["code"] = "write_concurrency_saturated",
                });
        }

        try
        {
            return await next(context);
        }
        finally
        {
            gate.Release();
        }
    }
}
