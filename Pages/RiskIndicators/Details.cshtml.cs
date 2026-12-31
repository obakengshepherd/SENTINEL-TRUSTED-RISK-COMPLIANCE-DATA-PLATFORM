using Microsoft.AspNetCore.Mvc.RazorPages;
using Npgsql;
using Sentinel.Api.Contracts;
using Sentinel.Services;

namespace Sentinel.Pages.RiskIndicators;

public sealed class DetailsModel(
    IIngestionService ingestionService,
    ILogger<DetailsModel> logger) : PageModel
{
    public RiskIndicatorResponse? RiskIndicator { get; private set; }
    public string? PageError { get; private set; }

    public async Task OnGetAsync(string? id, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(id, out var riskIndicatorId))
        {
            PageError = "The risk indicator identifier is not a valid UUID.";
            Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        try
        {
            RiskIndicator = await ingestionService.GetRiskIndicatorByIdAsync(
                riskIndicatorId,
                cancellationToken);
            if (RiskIndicator is null)
            {
                PageError = "The requested risk indicator was not found.";
                Response.StatusCode = StatusCodes.Status404NotFound;
            }
        }
        catch (NpgsqlException exception)
        {
            logger.LogError(exception, "Could not load risk indicator {RiskIndicatorId}.", riskIndicatorId);
            PageError = "Risk indicator details could not be loaded. Please try again later.";
            Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        }
    }
}
