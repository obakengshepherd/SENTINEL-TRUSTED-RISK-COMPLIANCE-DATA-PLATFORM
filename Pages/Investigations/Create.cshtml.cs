using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Npgsql;
using Sentinel.Api.Contracts;
using Sentinel.Services;

namespace Sentinel.Pages.Investigations;

public sealed class CreateModel(
    IIngestionService ingestionService,
    ILogger<CreateModel> logger) : PageModel
{
    [BindProperty, Required]
    public string? Reference { get; set; }

    [BindProperty, Required]
    public string? AssignedReviewer { get; set; }

    [BindProperty, Required]
    public string? Status { get; set; }

    [BindProperty, Required]
    public DateTimeOffset? OpenedAt { get; set; } = DateTimeOffset.Now;

    [BindProperty]
    public Guid? AlertId { get; set; }

    public string? PageError { get; private set; }

    public void OnGet()
    {
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        if (AlertId == Guid.Empty)
        {
            ModelState.AddModelError(nameof(AlertId), "Alert ID must be a valid non-empty UUID.");
        }

        if (!ModelState.IsValid)
        {
            return Page();
        }

        try
        {
            var investigation = await ingestionService.CreateInvestigationAsync(
                new CreateInvestigationRequest
                {
                    Reference = Reference,
                    AssignedReviewer = AssignedReviewer,
                    Status = Status,
                    OpenedAt = OpenedAt,
                    AlertId = AlertId
                },
                cancellationToken);
            if (investigation is null)
            {
                PageError = "The specified alert was not found.";
                Response.StatusCode = StatusCodes.Status404NotFound;
                return Page();
            }

            return RedirectToPage("./Details", new { id = investigation.Id });
        }
        catch (NpgsqlException exception)
        {
            logger.LogError(exception, "Could not create an investigation.");
            PageError = "The investigation could not be saved. Please try again later.";
            Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            return Page();
        }
    }
}
