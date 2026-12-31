using Microsoft.AspNetCore.Mvc.RazorPages;
using Npgsql;
using Sentinel.Api.Contracts;
using Sentinel.Services;

namespace Sentinel.Pages.SourceSystems;

public sealed class DetailsModel(
    IIngestionService ingestionService,
    ILogger<DetailsModel> logger) : PageModel
{
    public SourceSystemResponse? SourceSystem { get; private set; }
    public string? PageError { get; private set; }

    public async Task OnGetAsync(string? id, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(id, out var sourceSystemId))
        {
            PageError = "The source system identifier is not a valid UUID.";
            Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        try
        {
            SourceSystem = await ingestionService.GetSourceSystemByIdAsync(
                sourceSystemId,
                cancellationToken);
            if (SourceSystem is null)
            {
                PageError = "The requested source system was not found.";
                Response.StatusCode = StatusCodes.Status404NotFound;
            }
        }
        catch (NpgsqlException exception)
        {
            logger.LogError(exception, "Could not load source system {SourceSystemId}.", sourceSystemId);
            PageError = "Source system details could not be loaded. Please try again later.";
            Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        }
    }
}
