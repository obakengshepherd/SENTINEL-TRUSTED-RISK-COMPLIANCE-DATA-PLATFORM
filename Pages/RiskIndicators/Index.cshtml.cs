using Microsoft.AspNetCore.Mvc.RazorPages;
using Npgsql;
using Sentinel.Api.Contracts;
using Sentinel.Services;

namespace Sentinel.Pages.RiskIndicators;

public sealed class IndexModel(
    IIngestionService ingestionService,
    ILogger<IndexModel> logger) : PageModel
{
    public PagedResponse<RiskIndicatorResponse> Results { get; private set; } =
        new([], 20, 0, 0);

    public Guid? SourceSystemId { get; private set; }
    public string? IndicatorType { get; private set; }
    public int Limit { get; private set; } = 20;
    public int Offset { get; private set; }
    public string? PageError { get; private set; }

    public async Task OnGetAsync(
        Guid? sourceSystemId,
        string? indicatorType,
        int? limit,
        int? offset,
        CancellationToken cancellationToken)
    {
        if (Request.Query.TryGetValue("indicatorType", out var indicatorTypeValue))
        {
            indicatorType = indicatorTypeValue.ToString();
        }

        SourceSystemId = sourceSystemId;
        IndicatorType = indicatorType;
        Limit = limit ?? 20;
        Offset = offset ?? 0;

        if (!ModelState.IsValid)
        {
            PageError = "Some query values are invalid. Check the UUID and pagination values.";
            Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        if (indicatorType is not null && string.IsNullOrWhiteSpace(indicatorType))
        {
            PageError = "Indicator type filter cannot be empty.";
        }
        else if (Limit is < 1 or > 100)
        {
            PageError = "Limit must be between 1 and 100.";
        }
        else if (Offset < 0)
        {
            PageError = "Offset must be zero or greater.";
        }

        if (PageError is not null)
        {
            Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        try
        {
            Results = await ingestionService.GetRiskIndicatorsAsync(
                sourceSystemId,
                indicatorType,
                Limit,
                Offset,
                cancellationToken);
        }
        catch (NpgsqlException exception)
        {
            logger.LogError(exception, "Could not load risk indicators for the review page.");
            PageError = "Risk indicators could not be loaded. Please try again later.";
            Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        }
    }
}
