using Microsoft.AspNetCore.Http.HttpResults;
using Sentinel.Api.Contracts;
using Sentinel.Services;

namespace Sentinel.Api;

public static class EvidenceEndpoints
{
    public static void MapEvidenceEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost(
                "/api/v1/investigations/{id}/evidence",
                async Task<Results<
                    Created<EvidenceResponse>,
                    ValidationProblem,
                    ProblemHttpResult>> (
                    Guid id,
                    CreateEvidenceRequest? request,
                    IIngestionService ingestionService,
                    CancellationToken cancellationToken) =>
                {
                    var errors = RequestValidation.Validate(request);
                    if (errors.Count > 0)
                    {
                        return TypedResults.ValidationProblem(errors);
                    }

                    var evidence = await ingestionService.CreateEvidenceAsync(
                        id,
                        request!,
                        cancellationToken);
                    return evidence is null
                        ? TypedResults.Problem(
                            statusCode: StatusCodes.Status404NotFound,
                            title: "Investigation not found",
                            detail: "The referenced investigation does not exist.")
                        : TypedResults.Created(
                            $"/api/v1/evidence/{evidence.Id}",
                            evidence);
                })
            .WithName("CreateEvidence")
            .WithSummary("Record evidence")
            .WithDescription("Records evidence associated with an investigation.")
            .Produces<EvidenceResponse>(StatusCodes.Status201Created)
            .ProducesValidationProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound);

        endpoints.MapGet(
                "/api/v1/investigations/{id}/evidence",
                async Task<Results<
                    Ok<PagedResponse<EvidenceResponse>>,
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

                    var page = await ingestionService.GetEvidenceForInvestigationAsync(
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
            .WithName("ListInvestigationEvidence")
            .WithSummary("List investigation evidence")
            .WithDescription("Returns paginated evidence recorded for an investigation.")
            .Produces<PagedResponse<EvidenceResponse>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesValidationProblem(StatusCodes.Status400BadRequest);

        endpoints.MapGet(
                "/api/v1/evidence/{id}",
                async Task<Results<Ok<EvidenceResponse>, ProblemHttpResult>> (
                    Guid id,
                    IIngestionService ingestionService,
                    CancellationToken cancellationToken) =>
                {
                    var evidence = await ingestionService.GetEvidenceByIdAsync(
                        id,
                        cancellationToken);
                    return evidence is null
                        ? TypedResults.Problem(
                            statusCode: StatusCodes.Status404NotFound,
                            title: "Evidence not found",
                            detail: "No evidence exists with the requested identifier.")
                        : TypedResults.Ok(evidence);
                })
            .WithName("GetEvidenceById")
            .WithSummary("Get evidence")
            .WithDescription("Returns one evidence record by UUID.")
            .Produces<EvidenceResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound);
    }
}
