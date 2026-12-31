using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Npgsql;
using Sentinel.Api.Contracts;
using Sentinel.Services;

namespace Sentinel.Pages.Outcomes;

public sealed class CreateModel(
    IIngestionService ingestionService,
    ILogger<CreateModel> logger) : PageModel
{
    [BindProperty(SupportsGet = true)]
    public string? InvestigationId { get; set; }

    [BindProperty, Required]
    public string? OutcomeType { get; set; }

    [BindProperty, Required]
    public string? Rationale { get; set; }

    [BindProperty, Required]
    public string? Reviewer { get; set; }

    [BindProperty, Required]
    public DateTimeOffset? DecidedAt { get; set; } = DateTimeOffset.Now;

    public string? PageError { get; private set; }

    public async Task<IActionResult> OnGetAsync(CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(InvestigationId, out var investigationId))
        {
            return InvalidInvestigationId();
        }

        try
        {
            if (await ingestionService.GetInvestigationByIdAsync(
                    investigationId,
                    cancellationToken) is null)
            {
                PageError = "The requested investigation was not found.";
                Response.StatusCode = StatusCodes.Status404NotFound;
            }
        }
        catch (NpgsqlException exception)
        {
            logger.LogError(exception, "Could not load investigation {InvestigationId}.", investigationId);
            PageError = "The investigation could not be loaded. Please try again later.";
            Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        }

        return Page();
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(InvestigationId, out var investigationId))
        {
            return InvalidInvestigationId();
        }

        if (investigationId == Guid.Empty)
        {
            ModelState.AddModelError(
                nameof(InvestigationId),
                "Investigation ID must be a valid non-empty UUID.");
        }

        if (!ModelState.IsValid)
        {
            return Page();
        }

        try
        {
            var outcome = await ingestionService.CreateReviewOutcomeAsync(
                investigationId,
                new CreateReviewOutcomeRequest
                {
                    OutcomeType = OutcomeType,
                    Rationale = Rationale,
                    Reviewer = Reviewer,
                    DecidedAt = DecidedAt
                },
                cancellationToken);
            if (outcome is null)
            {
                PageError = "The specified investigation was not found.";
                Response.StatusCode = StatusCodes.Status404NotFound;
                return Page();
            }

            return RedirectToPage(
                "/Investigations/Details",
                new { id = outcome.InvestigationId });
        }
        catch (NpgsqlException exception)
        {
            logger.LogError(exception, "Could not record an outcome for {InvestigationId}.", investigationId);
            PageError = "The review outcome could not be saved. Please try again later.";
            Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            return Page();
        }
    }

    private IActionResult InvalidInvestigationId()
    {
        PageError = "The investigation identifier is not a valid UUID.";
        Response.StatusCode = StatusCodes.Status400BadRequest;
        return Page();
    }
}
