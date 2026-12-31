using Microsoft.AspNetCore.Http.HttpResults;
using Sentinel.Api.Contracts;
using Sentinel.Services;

namespace Sentinel.Api;

public static class RiskIndicatorEndpoints
{
    public static void MapRiskIndicatorEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(
                "/api/v1/risk-indicators",
                async Task<Results<
                    Ok<PagedResponse<RiskIndicatorResponse>>,
                    ValidationProblem>> (
                    Guid? sourceSystemId,
                    string? indicatorType,
                    int? limit,
                    int? offset,
                    IIngestionService ingestionService,
                    CancellationToken cancellationToken) =>
                {
                    var errors = RequestValidation.ValidateRetrievalQuery(
                        limit,
                        offset,
                        (nameof(indicatorType), indicatorType));
                    if (errors.Count > 0)
                    {
                        return TypedResults.ValidationProblem(errors);
                    }

                    var page = await ingestionService.GetRiskIndicatorsAsync(
                        sourceSystemId,
                        indicatorType,
                        limit ?? RequestValidation.DefaultPageLimit,
                        offset ?? 0,
                        cancellationToken);
                    return TypedResults.Ok(page);
                })
            .WithName("ListRiskIndicators")
            .WithSummary("List risk indicators")
            .WithDescription("Returns risk indicators with optional source, type, and pagination filters.")
            .Produces<PagedResponse<RiskIndicatorResponse>>(StatusCodes.Status200OK)
            .ProducesValidationProblem(StatusCodes.Status400BadRequest);

        endpoints.MapGet(
                "/api/v1/risk-indicators/{id}",
                async Task<Results<Ok<RiskIndicatorResponse>, ProblemHttpResult>> (
                    Guid id,
                    IIngestionService ingestionService,
                    CancellationToken cancellationToken) =>
                {
                    var riskIndicator = await ingestionService.GetRiskIndicatorByIdAsync(
                        id,
                        cancellationToken);
                    return riskIndicator is null
                        ? TypedResults.Problem(
                            statusCode: StatusCodes.Status404NotFound,
                            title: "Risk indicator not found",
                            detail: "No risk indicator exists with the requested identifier.")
                        : TypedResults.Ok(riskIndicator);
                })
            .WithName("GetRiskIndicatorById")
            .WithSummary("Get a risk indicator")
            .WithDescription("Returns one risk indicator by UUID.")
            .Produces<RiskIndicatorResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound);

        endpoints.MapPost(
                "/api/v1/risk-indicators",
                async Task<Results<
                    Created<RiskIndicatorResponse>,
                    ValidationProblem,
                    ProblemHttpResult>> (
                    CreateRiskIndicatorRequest? request,
                    IIngestionService ingestionService,
                    CancellationToken cancellationToken) =>
                {
                    var errors = RequestValidation.Validate(request);
                    if (request?.SourceSystemId == Guid.Empty)
                    {
                        RequestValidation.AddError(
                            errors,
                            nameof(request.SourceSystemId),
                            "The source system identifier must not be empty.");
                    }

                    if (errors.Count > 0)
                    {
                        return TypedResults.ValidationProblem(errors);
                    }

                    var response = await ingestionService.CreateRiskIndicatorAsync(
                        request!,
                        cancellationToken);
                    return response is null
                        ? TypedResults.Problem(
                            statusCode: StatusCodes.Status404NotFound,
                            title: "Source system not found",
                            detail: "The referenced source system does not exist.")
                        : TypedResults.Created(
                            $"/api/v1/risk-indicators/{response.Id}",
                            response);
                })
            .WithName("CreateRiskIndicator")
            .WithSummary("Create a risk indicator")
            .WithDescription("Records an observed risk or compliance signal.")
            .Produces<RiskIndicatorResponse>(StatusCodes.Status201Created)
            .ProducesValidationProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound);
    }
}
