using Microsoft.AspNetCore.Http.HttpResults;
using Sentinel.Api.Contracts;
using Sentinel.Services;

namespace Sentinel.Api;

public static class InvestigationEndpoints
{
    public static void MapInvestigationEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(
                "/api/v1/investigations",
                async Task<Results<
                    Ok<PagedResponse<InvestigationResponse>>,
                    ValidationProblem>> (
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

                    var page = await ingestionService.GetInvestigationsAsync(
                        limit ?? RequestValidation.DefaultPageLimit,
                        offset ?? 0,
                        cancellationToken);
                    return TypedResults.Ok(page);
                })
            .WithName("ListInvestigations")
            .WithSummary("List investigations")
            .WithDescription("Returns investigations using limit-offset pagination.")
            .Produces<PagedResponse<InvestigationResponse>>(StatusCodes.Status200OK)
            .ProducesValidationProblem(StatusCodes.Status400BadRequest);

        endpoints.MapGet(
                "/api/v1/investigations/{id}",
                async Task<Results<Ok<InvestigationResponse>, ProblemHttpResult>> (
                    Guid id,
                    IIngestionService ingestionService,
                    CancellationToken cancellationToken) =>
                {
                    var investigation =
                        await ingestionService.GetInvestigationByIdAsync(
                            id,
                            cancellationToken);
                    return investigation is null
                        ? TypedResults.Problem(
                            statusCode: StatusCodes.Status404NotFound,
                            title: "Investigation not found",
                            detail: "No investigation exists with the requested identifier.")
                        : TypedResults.Ok(investigation);
                })
            .WithName("GetInvestigationById")
            .WithSummary("Get an investigation")
            .WithDescription("Returns one investigation by UUID.")
            .Produces<InvestigationResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound);

        endpoints.MapPost(
                "/api/v1/investigations",
                async Task<Results<
                    Created<InvestigationResponse>,
                    ValidationProblem,
                    ProblemHttpResult>> (
                    CreateInvestigationRequest? request,
                    IIngestionService ingestionService,
                    CancellationToken cancellationToken) =>
                {
                    var errors = RequestValidation.Validate(request);
                    if (request?.AlertId == Guid.Empty)
                    {
                        RequestValidation.AddError(
                            errors,
                            nameof(request.AlertId),
                            "The alert identifier must not be empty.");
                    }

                    if (errors.Count > 0)
                    {
                        return TypedResults.ValidationProblem(errors);
                    }

                    var investigation = await ingestionService.CreateInvestigationAsync(
                        request!,
                        cancellationToken);
                    return investigation is null
                        ? TypedResults.Problem(
                            statusCode: StatusCodes.Status404NotFound,
                            title: "Alert not found",
                            detail: "The referenced alert does not exist.")
                        : TypedResults.Created(
                            $"/api/v1/investigations/{investigation.Id}",
                            investigation);
                })
            .WithName("CreateInvestigation")
            .WithSummary("Create an investigation")
            .WithDescription("Opens an investigation, optionally linked to an alert.")
            .Produces<InvestigationResponse>(StatusCodes.Status201Created)
            .ProducesValidationProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound);
    }
}
