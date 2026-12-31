using Sentinel.Api.Contracts;

namespace Sentinel.Services;

public interface IIngestionService
{
    Task<SourceSystemResponse> CreateSourceSystemAsync(
        CreateSourceSystemRequest request,
        CancellationToken cancellationToken);

    Task<RiskIndicatorResponse?> CreateRiskIndicatorAsync(
        CreateRiskIndicatorRequest request,
        CancellationToken cancellationToken);

    Task<AlertResponse?> CreateAlertAsync(
        CreateAlertRequest request,
        CancellationToken cancellationToken);
}
