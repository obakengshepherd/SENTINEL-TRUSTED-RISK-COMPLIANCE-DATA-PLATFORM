using Microsoft.AspNetCore.Http.HttpResults;
using Sentinel.Api.Contracts;
using Sentinel.Services;

namespace Sentinel.Api;

public static class AlertEndpoints
{
    public static void MapAlertEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(
                "/api/v1/alerts",
                async Task<Results<
                    Ok<PagedResponse<AlertResponse>>,
                    ValidationProblem>> (
                    string? status,
                    Guid? riskIndicatorId,
                    int? limit,
                    int? offset,
                    IIngestionService ingestionService,
                    CancellationToken cancellationToken) =>
                {
                    var errors = RequestValidation.ValidateRetrievalQuery(
                        limit,
                        offset,
                        (nameof(status), status));
                    if (errors.Count > 0)
                    {
                        return TypedResults.ValidationProblem(errors);
                    }

                    var page = await ingestionService.GetAlertsAsync(
                        status,
                        riskIndicatorId,
                        limit ?? RequestValidation.DefaultPageLimit,
                        offset ?? 0,
                        cancellationToken);
                    return TypedResults.Ok(page);
                })
            .WithName("ListAlerts")
            .WithSummary("List alerts")
            .WithDescription("Returns alerts with optional status, indicator, and pagination filters.")
            .Produces<PagedResponse<AlertResponse>>(StatusCodes.Status200OK)
            .ProducesValidationProblem(StatusCodes.Status400BadRequest);

        endpoints.MapGet(
                "/api/v1/alerts/{id}",
                async Task<Results<Ok<AlertResponse>, ProblemHttpResult>> (
                    Guid id,
                    IIngestionService ingestionService,
                    CancellationToken cancellationToken) =>
                {
                    var alert = await ingestionService.GetAlertByIdAsync(
                        id,
                        cancellationToken);
                    return alert is null
                        ? TypedResults.Problem(
                            statusCode: StatusCodes.Status404NotFound,
                            title: "Alert not found",
                            detail: "No alert exists with the requested identifier.")
                        : TypedResults.Ok(alert);
                })
            .WithName("GetAlertById")
            .WithSummary("Get an alert")
            .WithDescription("Returns one alert by UUID.")
            .Produces<AlertResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound);

        endpoints.MapPost(
                "/api/v1/alerts",
                async Task<Results<
                    Created<AlertResponse>,
                    ValidationProblem,
                    ProblemHttpResult>> (
                    CreateAlertRequest? request,
                    IIngestionService ingestionService,
                    CancellationToken cancellationToken) =>
                {
                    var errors = RequestValidation.Validate(request);
                    if (request?.RiskIndicatorId == Guid.Empty)
                    {
                        RequestValidation.AddError(
                            errors,
                            nameof(request.RiskIndicatorId),
                            "The risk indicator identifier must not be empty.");
                    }

                    if (errors.Count > 0)
                    {
                        return TypedResults.ValidationProblem(errors);
                    }

                    var response = await ingestionService.CreateAlertAsync(
                        request!,
                        cancellationToken);
                    return response is null
                        ? TypedResults.Problem(
                            statusCode: StatusCodes.Status404NotFound,
                            title: "Risk indicator not found",
                            detail: "The referenced risk indicator does not exist.")
                        : TypedResults.Created(
                            $"/api/v1/alerts/{response.Id}",
                            response);
                })
            .WithName("CreateAlert")
            .WithSummary("Create an alert")
            .WithDescription("Records an item raised for review and attention.")
            .Produces<AlertResponse>(StatusCodes.Status201Created)
            .ProducesValidationProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound);
    }
}
