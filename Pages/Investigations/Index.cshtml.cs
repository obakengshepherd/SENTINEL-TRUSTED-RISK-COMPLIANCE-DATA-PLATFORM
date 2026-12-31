using Microsoft.AspNetCore.Mvc.RazorPages;
using Npgsql;
using Sentinel.Api.Contracts;
using Sentinel.Services;

namespace Sentinel.Pages.Investigations;

public sealed class IndexModel(
    IIngestionService ingestionService,
    ILogger<IndexModel> logger) : PageModel
{
    public PagedResponse<InvestigationResponse> Results { get; private set; } =
        new([], 20, 0, 0);

    public int Limit { get; private set; } = 20;
    public int Offset { get; private set; }
    public string? PageError { get; private set; }

    public async Task OnGetAsync(
        int? limit,
        int? offset,
        CancellationToken cancellationToken)
    {
        Limit = limit ?? 20;
        Offset = offset ?? 0;

        if (!ModelState.IsValid)
        {
            PageError = "Some pagination values are invalid. Correct them and try again.";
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
            Results = await ingestionService.GetInvestigationsAsync(
                Limit,
                Offset,
                cancellationToken);
        }
        catch (NpgsqlException exception)
        {
            logger.LogError(exception, "Could not load investigations for the review page.");
            PageError = "Investigations could not be loaded. Please try again later.";
            Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        }
    }
}
