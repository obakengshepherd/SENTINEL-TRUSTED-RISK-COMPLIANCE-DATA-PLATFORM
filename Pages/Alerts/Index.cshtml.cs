using Microsoft.AspNetCore.Mvc.RazorPages;
using Npgsql;
using Sentinel.Api.Contracts;
using Sentinel.Services;

namespace Sentinel.Pages.Alerts;

public sealed class IndexModel(
    IIngestionService ingestionService,
    ILogger<IndexModel> logger) : PageModel
{
    public PagedResponse<AlertResponse> Results { get; private set; } =
        new([], 20, 0, 0);

    public string? Status { get; private set; }
    public Guid? RiskIndicatorId { get; private set; }
    public int Limit { get; private set; } = 20;
    public int Offset { get; private set; }
    public string? PageError { get; private set; }

    public async Task OnGetAsync(
        string? status,
        Guid? riskIndicatorId,
        int? limit,
        int? offset,
        CancellationToken cancellationToken)
    {
        if (Request.Query.TryGetValue("status", out var statusValue))
        {
            status = statusValue.ToString();
        }

        Status = status;
        RiskIndicatorId = riskIndicatorId;
        Limit = limit ?? 20;
        Offset = offset ?? 0;

        if (!ModelState.IsValid)
        {
            PageError = "Some query values are invalid. Check the UUID and pagination values.";
            Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        if (status is not null && string.IsNullOrWhiteSpace(status))
        {
            PageError = "Alert status filter cannot be empty.";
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
            Results = await ingestionService.GetAlertsAsync(
                status,
                riskIndicatorId,
                Limit,
                Offset,
                cancellationToken);
        }
        catch (NpgsqlException exception)
        {
            logger.LogError(exception, "Could not load alerts for the review page.");
            PageError = "Alerts could not be loaded. Please try again later.";
            Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        }
    }
}
