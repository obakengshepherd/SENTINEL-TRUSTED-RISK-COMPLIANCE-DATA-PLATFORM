using Microsoft.AspNetCore.Http.HttpResults;
using Sentinel.Api.Contracts;
using Sentinel.Services;

namespace Sentinel.Api;

public static class RiskIndicatorEndpoints
{
    public static void MapRiskIndicatorEndpoints(this IEndpointRouteBuilder endpoints)
    {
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
