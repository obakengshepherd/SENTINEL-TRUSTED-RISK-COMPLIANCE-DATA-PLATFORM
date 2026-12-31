using Microsoft.AspNetCore.Http.HttpResults;
using Sentinel.Api.Contracts;
using Sentinel.Services;

namespace Sentinel.Api;

public static class SourceSystemEndpoints
{
    public static void MapSourceSystemEndpoints(this IEndpointRouteBuilder endpoints)
    {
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
