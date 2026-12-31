using Microsoft.AspNetCore.Mvc.RazorPages;
using Npgsql;
using Sentinel.Api.Contracts;
using Sentinel.Services;

namespace Sentinel.Pages.Alerts;

public sealed class DetailsModel(
    IIngestionService ingestionService,
    ILogger<DetailsModel> logger) : PageModel
{
    public AlertResponse? Alert { get; private set; }
    public string? PageError { get; private set; }

    public async Task OnGetAsync(string? id, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(id, out var alertId))
        {
            PageError = "The alert identifier is not a valid UUID.";
            Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        try
        {
            Alert = await ingestionService.GetAlertByIdAsync(alertId, cancellationToken);
            if (Alert is null)
            {
                PageError = "The requested alert was not found.";
                Response.StatusCode = StatusCodes.Status404NotFound;
            }
        }
        catch (NpgsqlException exception)
        {
            logger.LogError(exception, "Could not load alert {AlertId}.", alertId);
            PageError = "Alert details could not be loaded. Please try again later.";
            Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        }
    }
}
