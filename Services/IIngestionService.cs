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

    Task<PagedResponse<SourceSystemResponse>> GetSourceSystemsAsync(
        string? sourceName,
        int limit,
        int offset,
        CancellationToken cancellationToken);

    Task<SourceSystemResponse?> GetSourceSystemByIdAsync(
        Guid id,
        CancellationToken cancellationToken);

    Task<PagedResponse<RiskIndicatorResponse>> GetRiskIndicatorsAsync(
        Guid? sourceSystemId,
        string? indicatorType,
        int limit,
        int offset,
        CancellationToken cancellationToken);

    Task<RiskIndicatorResponse?> GetRiskIndicatorByIdAsync(
        Guid id,
        CancellationToken cancellationToken);

    Task<PagedResponse<AlertResponse>> GetAlertsAsync(
        string? status,
        Guid? riskIndicatorId,
        int limit,
        int offset,
        CancellationToken cancellationToken);

    Task<AlertResponse?> GetAlertByIdAsync(
        Guid id,
        CancellationToken cancellationToken);

    Task<InvestigationResponse?> CreateInvestigationAsync(
        CreateInvestigationRequest request,
        CancellationToken cancellationToken);

    Task<PagedResponse<InvestigationResponse>> GetInvestigationsAsync(
        int limit,
        int offset,
        CancellationToken cancellationToken);

    Task<InvestigationResponse?> GetInvestigationByIdAsync(
        Guid id,
        CancellationToken cancellationToken);

    Task<EvidenceResponse?> CreateEvidenceAsync(
        Guid investigationId,
        CreateEvidenceRequest request,
        CancellationToken cancellationToken);

    Task<PagedResponse<EvidenceResponse>?> GetEvidenceForInvestigationAsync(
        Guid investigationId,
        int limit,
        int offset,
        CancellationToken cancellationToken);

    Task<EvidenceResponse?> GetEvidenceByIdAsync(
        Guid id,
        CancellationToken cancellationToken);

    Task<ReviewOutcomeResponse?> CreateReviewOutcomeAsync(
        Guid investigationId,
        CreateReviewOutcomeRequest request,
        CancellationToken cancellationToken);

    Task<PagedResponse<ReviewOutcomeResponse>?> GetOutcomesForInvestigationAsync(
        Guid investigationId,
        int limit,
        int offset,
        CancellationToken cancellationToken);

    Task<ReviewOutcomeResponse?> GetReviewOutcomeByIdAsync(
        Guid id,
        CancellationToken cancellationToken);
}
