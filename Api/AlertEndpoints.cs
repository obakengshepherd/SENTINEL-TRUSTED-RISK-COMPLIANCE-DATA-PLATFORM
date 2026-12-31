using Microsoft.AspNetCore.Http.HttpResults;
using Sentinel.Api.Contracts;
using Sentinel.Services;

namespace Sentinel.Api;

public static class AlertEndpoints
{
    public static void MapAlertEndpoints(this IEndpointRouteBuilder endpoints)
    {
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
