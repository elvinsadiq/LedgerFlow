using LedgerFlow.Api.Concurrency;
using LedgerFlow.Core.Entries;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace LedgerFlow.Api.Endpoints;

internal static class EntryEndpoints
{
    public static IEndpointRouteBuilder MapEntryEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/v1/entries");

        group.MapPost("/", PostEntryAsync)
            .AddEndpointFilter<WriteConcurrencyEndpointFilter>()
            .WithName("PostJournalEntry");

        group.MapPost("/{id:guid}/reverse", ReverseEntryAsync)
            .AddEndpointFilter<WriteConcurrencyEndpointFilter>()
            .WithName("ReverseJournalEntry");

        return routes;
    }

    private static async Task<Results<Created<JournalEntryResponse>, Ok<JournalEntryResponse>, ProblemHttpResult>> PostEntryAsync(
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
        PostEntryRequest request,
        PostJournalEntryHandler handler,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(idempotencyKey))
        {
            return MissingIdempotencyKey();
        }

        var lines = request.Lines?
            .Select(x => new PostJournalLineCommand(x.AccountId, x.Direction, x.AmountMinor))
            .ToArray() ?? [];

        var command = new PostJournalEntryCommand(
            idempotencyKey,
            request.Reference,
            request.Description,
            request.Currency,
            lines);

        var result = await handler.HandleAsync(command, cancellationToken);
        if (!result.IsSuccess)
        {
            return result.Error.ToProblem();
        }

        if (result.Value.IsReplay)
        {
            httpContext.Response.Headers["Idempotent-Replayed"] = "true";
            return TypedResults.Ok(result.Value.Entry);
        }

        return TypedResults.Created($"/api/v1/entries/{result.Value.Entry.Id}", result.Value.Entry);
    }

    private static async Task<Results<Created<JournalEntryResponse>, Ok<JournalEntryResponse>, ProblemHttpResult>> ReverseEntryAsync(
        Guid id,
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
        ReverseEntryRequest? request,
        ReverseJournalEntryHandler handler,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(idempotencyKey))
        {
            return MissingIdempotencyKey();
        }

        var command = new ReverseJournalEntryCommand(id, idempotencyKey, request?.Reason);
        var result = await handler.HandleAsync(command, cancellationToken);
        if (!result.IsSuccess)
        {
            return result.Error.ToProblem();
        }

        if (result.Value.IsReplay)
        {
            httpContext.Response.Headers["Idempotent-Replayed"] = "true";
            return TypedResults.Ok(result.Value.Entry);
        }

        return TypedResults.Created($"/api/v1/entries/{result.Value.Entry.Id}", result.Value.Entry);
    }

    private static ProblemHttpResult MissingIdempotencyKey() =>
        TypedResults.Problem(
            detail: "The Idempotency-Key header is required for journal entry writes.",
            statusCode: StatusCodes.Status400BadRequest,
            title: "Validation error",
            extensions: new Dictionary<string, object?>
            {
                ["code"] = "missing_idempotency_key",
            });

    internal sealed record PostLineRequest(
        Guid AccountId,
        EntryDirection Direction,
        long AmountMinor);

    internal sealed record PostEntryRequest(
        string Reference,
        string? Description,
        string Currency,
        IReadOnlyList<PostLineRequest>? Lines);

    internal sealed record ReverseEntryRequest(string? Reason);
}
