using Microsoft.AspNetCore.Mvc.RazorPages;
using Npgsql;
using Sentinel.Api.Contracts;
using Sentinel.Services;

namespace Sentinel.Pages.Investigations;

public sealed class DetailsModel(
    IIngestionService ingestionService,
    ILogger<DetailsModel> logger) : PageModel
{
    public InvestigationResponse? Investigation { get; private set; }
    public IReadOnlyList<EvidenceResponse> Evidence { get; private set; } = [];
    public IReadOnlyList<ReviewOutcomeResponse> Outcomes { get; private set; } = [];
    public string? PageError { get; private set; }

    public async Task OnGetAsync(string? id, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(id, out var investigationId))
        {
            PageError = "The investigation identifier is not a valid UUID.";
            Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        try
        {
            Investigation = await ingestionService.GetInvestigationByIdAsync(
                investigationId,
                cancellationToken);
            if (Investigation is null)
            {
                PageError = "The requested investigation was not found.";
                Response.StatusCode = StatusCodes.Status404NotFound;
                return;
            }

            Evidence = await ReadAllAsync(
                offset => ingestionService.GetEvidenceForInvestigationAsync(
                    investigationId,
                    100,
                    offset,
                    cancellationToken));
            Outcomes = await ReadAllAsync(
                offset => ingestionService.GetOutcomesForInvestigationAsync(
                    investigationId,
                    100,
                    offset,
                    cancellationToken));
        }
        catch (NpgsqlException exception)
        {
            logger.LogError(
                exception,
                "Could not load investigation {InvestigationId}.",
                investigationId);
            PageError = "Investigation details could not be loaded. Please try again later.";
            Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        }
    }

    private static async Task<IReadOnlyList<T>> ReadAllAsync<T>(
        Func<int, Task<PagedResponse<T>?>> retrievePage)
    {
        var items = new List<T>();
        var offset = 0;
        long totalCount;
        do
        {
            var page = await retrievePage(offset)
                ?? throw new InvalidOperationException(
                    "The investigation was not found while loading its related records.");
            items.AddRange(page.Items);
            totalCount = page.TotalCount;
            offset += page.Items.Count;
        }
        while (offset < totalCount);

        return items;
    }
}
