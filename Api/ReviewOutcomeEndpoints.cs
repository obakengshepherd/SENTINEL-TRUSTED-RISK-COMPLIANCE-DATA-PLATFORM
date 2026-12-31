using Microsoft.AspNetCore.Http.HttpResults;
using Sentinel.Api.Contracts;
using Sentinel.Services;

namespace Sentinel.Api;

public static class ReviewOutcomeEndpoints
{
    public static void MapReviewOutcomeEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost(
                "/api/v1/investigations/{id}/outcomes",
                async Task<Results<
                    Created<ReviewOutcomeResponse>,
                    ValidationProblem,
                    ProblemHttpResult>> (
                    Guid id,
                    CreateReviewOutcomeRequest? request,
                    IIngestionService ingestionService,
                    CancellationToken cancellationToken) =>
                {
                    var errors = RequestValidation.Validate(request);
                    if (errors.Count > 0)
                    {
                        return TypedResults.ValidationProblem(errors);
                    }

                    var outcome = await ingestionService.CreateReviewOutcomeAsync(
                        id,
                        request!,
                        cancellationToken);
                    return outcome is null
                        ? TypedResults.Problem(
                            statusCode: StatusCodes.Status404NotFound,
                            title: "Investigation not found",
                            detail: "The referenced investigation does not exist.")
                        : TypedResults.Created(
                            $"/api/v1/outcomes/{outcome.Id}",
                            outcome);
                })
            .WithName("CreateReviewOutcome")
            .WithSummary("Record a review outcome")
            .WithDescription("Records a review conclusion and rationale.")
            .Produces<ReviewOutcomeResponse>(StatusCodes.Status201Created)
            .ProducesValidationProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound);

        endpoints.MapGet(
                "/api/v1/investigations/{id}/outcomes",
                async Task<Results<
                    Ok<PagedResponse<ReviewOutcomeResponse>>,
                    ProblemHttpResult,
                    ValidationProblem>> (
                    Guid id,
                    int? limit,
                    int? offset,
                    IIngestionService ingestionService,
                    CancellationToken cancellationToken) =>
                {
                    var errors = RequestValidation.ValidateRetrievalQuery(limit, offset);
                    if (errors.Count > 0)
                    {
                        return TypedResults.ValidationProblem(errors);
                    }

                    var page = await ingestionService.GetOutcomesForInvestigationAsync(
                        id,
                        limit ?? RequestValidation.DefaultPageLimit,
                        offset ?? 0,
                        cancellationToken);
                    return page is null
                        ? TypedResults.Problem(
                            statusCode: StatusCodes.Status404NotFound,
                            title: "Investigation not found",
                            detail: "No investigation exists with the requested identifier.")
                        : TypedResults.Ok(page);
                })
            .WithName("ListInvestigationOutcomes")
            .WithSummary("List investigation outcomes")
            .WithDescription("Returns paginated review outcomes recorded for an investigation.")
            .Produces<PagedResponse<ReviewOutcomeResponse>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesValidationProblem(StatusCodes.Status400BadRequest);

        endpoints.MapGet(
                "/api/v1/outcomes/{id}",
                async Task<Results<Ok<ReviewOutcomeResponse>, ProblemHttpResult>> (
                    Guid id,
                    IIngestionService ingestionService,
                    CancellationToken cancellationToken) =>
                {
                    var outcome = await ingestionService.GetReviewOutcomeByIdAsync(
                        id,
                        cancellationToken);
                    return outcome is null
                        ? TypedResults.Problem(
                            statusCode: StatusCodes.Status404NotFound,
                            title: "Review outcome not found",
                            detail: "No review outcome exists with the requested identifier.")
                        : TypedResults.Ok(outcome);
                })
            .WithName("GetReviewOutcomeById")
            .WithSummary("Get a review outcome")
            .WithDescription("Returns one review outcome by UUID.")
            .Produces<ReviewOutcomeResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound);
    }
}
