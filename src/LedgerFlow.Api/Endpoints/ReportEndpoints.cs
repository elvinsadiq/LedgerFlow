using LedgerFlow.Core.Reports;
using Microsoft.AspNetCore.Http.HttpResults;

namespace LedgerFlow.Api.Endpoints;

internal static class ReportEndpoints
{
    public static IEndpointRouteBuilder MapReportEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/v1/reports");

        group.MapGet("/trial-balance", GetTrialBalanceAsync).WithName("GetTrialBalance");
        group.MapGet("/daily-volume", GetDailyVolumeAsync).WithName("GetDailyVolume");

        return routes;
    }

    private static async Task<Results<Ok<TrialBalanceReport>, ProblemHttpResult>> GetTrialBalanceAsync(
        string? currency,
        LedgerReportService service,
        CancellationToken cancellationToken)
    {
        var result = await service.GetTrialBalanceAsync(currency, cancellationToken);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.Error.ToProblem();
    }

    private static async Task<Results<Ok<IReadOnlyList<DailyVolumeBucket>>, ProblemHttpResult>> GetDailyVolumeAsync(
        DateOnly? from,
        DateOnly? to,
        string? currency,
        LedgerReportService service,
        CancellationToken cancellationToken)
    {
        var result = await service.GetDailyVolumeAsync(from, to, currency, cancellationToken);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.Error.ToProblem();
    }
}
