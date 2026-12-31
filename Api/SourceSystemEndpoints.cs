using Microsoft.AspNetCore.Http.HttpResults;
using Sentinel.Api.Contracts;
using Sentinel.Services;

namespace Sentinel.Api;

public static class SourceSystemEndpoints
{
    public static void MapSourceSystemEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(
                "/api/v1/source-systems",
                async Task<Results<
                    Ok<PagedResponse<SourceSystemResponse>>,
                    ValidationProblem>> (
                    string? sourceName,
                    int? limit,
                    int? offset,
                    IIngestionService ingestionService,
                    CancellationToken cancellationToken) =>
                {
                    var errors = RequestValidation.ValidateRetrievalQuery(
                        limit,
                        offset,
                        (nameof(sourceName), sourceName));
                    if (errors.Count > 0)
                    {
                        return TypedResults.ValidationProblem(errors);
                    }

                    var page = await ingestionService.GetSourceSystemsAsync(
                        sourceName,
                        limit ?? RequestValidation.DefaultPageLimit,
                        offset ?? 0,
                        cancellationToken);
                    return TypedResults.Ok(page);
                })
            .WithName("ListSourceSystems")
            .WithSummary("List source systems")
            .WithDescription("Returns source systems with optional partial-name filtering and pagination.")
            .Produces<PagedResponse<SourceSystemResponse>>(StatusCodes.Status200OK)
            .ProducesValidationProblem(StatusCodes.Status400BadRequest);

        endpoints.MapGet(
                "/api/v1/source-systems/{id}",
                async Task<Results<Ok<SourceSystemResponse>, ProblemHttpResult>> (
                    Guid id,
                    IIngestionService ingestionService,
                    CancellationToken cancellationToken) =>
                {
                    var sourceSystem = await ingestionService.GetSourceSystemByIdAsync(
                        id,
                        cancellationToken);
                    return sourceSystem is null
                        ? TypedResults.Problem(
                            statusCode: StatusCodes.Status404NotFound,
                            title: "Source system not found",
                            detail: "No source system exists with the requested identifier.")
                        : TypedResults.Ok(sourceSystem);
                })
            .WithName("GetSourceSystemById")
            .WithSummary("Get a source system")
            .WithDescription("Returns one source system by UUID.")
            .Produces<SourceSystemResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound);

        endpoints.MapPost(
                "/api/v1/source-systems",
                async Task<Results<Created<SourceSystemResponse>, ValidationProblem>> (
                    CreateSourceSystemRequest? request,
                    IIngestionService ingestionService,
                    CancellationToken cancellationToken) =>
                {
                    var errors = RequestValidation.Validate(request);
                    if (errors.Count > 0)
                    {
                        return TypedResults.ValidationProblem(errors);
                    }

                    var response = await ingestionService.CreateSourceSystemAsync(
                        request!,
                        cancellationToken);
                    return TypedResults.Created(
                        $"/api/v1/source-systems/{response.Id}",
                        response);
                })
            .WithName("CreateSourceSystem")
            .WithSummary("Create a source system")
            .WithDescription("Records the system from which information originates.")
            .Produces<SourceSystemResponse>(StatusCodes.Status201Created)
            .ProducesValidationProblem(StatusCodes.Status400BadRequest);
    }
}
