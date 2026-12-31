using Microsoft.AspNetCore.Mvc.RazorPages;
using Npgsql;
using Sentinel.Api.Contracts;
using Sentinel.Services;

namespace Sentinel.Pages.SourceSystems;

public sealed class IndexModel(
    IIngestionService ingestionService,
    ILogger<IndexModel> logger) : PageModel
{
    public PagedResponse<SourceSystemResponse> Results { get; private set; } =
        new([], 20, 0, 0);

    public string? SourceName { get; private set; }
    public int Limit { get; private set; } = 20;
    public int Offset { get; private set; }
    public string? PageError { get; private set; }

    public async Task OnGetAsync(
        string? sourceName,
        int? limit,
        int? offset,
        CancellationToken cancellationToken)
    {
        if (Request.Query.TryGetValue("sourceName", out var sourceNameValue))
        {
            sourceName = sourceNameValue.ToString();
        }

        SourceName = sourceName;
        Limit = limit ?? 20;
        Offset = offset ?? 0;

        if (!ModelState.IsValid)
        {
            PageError = "Some query values are invalid. Correct them and try again.";
            Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        if (sourceName is not null && string.IsNullOrWhiteSpace(sourceName))
        {
            PageError = "Source name filter cannot be empty.";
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
            Results = await ingestionService.GetSourceSystemsAsync(
                sourceName,
                Limit,
                Offset,
                cancellationToken);
        }
        catch (NpgsqlException exception)
        {
            logger.LogError(exception, "Could not load source systems for the review page.");
            PageError = "Source systems could not be loaded. Please try again later.";
            Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        }
    }
}
