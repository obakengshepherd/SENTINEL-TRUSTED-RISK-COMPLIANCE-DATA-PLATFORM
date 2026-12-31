using System.ComponentModel.DataAnnotations;

namespace Sentinel.Api.Contracts;

/// <summary>Payload for creating an investigation.</summary>
public sealed record CreateInvestigationRequest
{
    /// <summary>Reference identifying the investigation.</summary>
    [Required]
    public string? Reference { get; init; }

    /// <summary>Reviewer assigned when the investigation is opened.</summary>
    [Required]
    public string? AssignedReviewer { get; init; }

    /// <summary>Current recorded status of the investigation.</summary>
    [Required]
    public string? Status { get; init; }

    /// <summary>Date and time when the investigation was opened.</summary>
    [Required]
    public DateTimeOffset? OpenedAt { get; init; }

    /// <summary>Optional identifier of the related alert.</summary>
    public Guid? AlertId { get; init; }
}

/// <summary>Investigation record returned by the API.</summary>
public sealed record InvestigationResponse(
    Guid Id,
    string Reference,
    string AssignedReviewer,
    string Status,
    DateTimeOffset OpenedAt,
    Guid? AlertId);

/// <summary>Payload for recording evidence against an investigation.</summary>
public sealed record CreateEvidenceRequest
{
    /// <summary>Type describing the recorded evidence.</summary>
    [Required]
    public string? EvidenceType { get; init; }

    /// <summary>Description of the information supporting or challenging the review.</summary>
    [Required]
    public string? Description { get; init; }

    /// <summary>Reference to the evidence source.</summary>
    [Required]
    public string? SourceReference { get; init; }

    /// <summary>Date and time when the evidence was recorded.</summary>
    [Required]
    public DateTimeOffset? RecordedAt { get; init; }
}

/// <summary>Evidence record returned by the API.</summary>
public sealed record EvidenceResponse(
    Guid Id,
    string EvidenceType,
    string Description,
    string SourceReference,
    DateTimeOffset RecordedAt,
    Guid InvestigationId);

/// <summary>Payload for recording a review outcome.</summary>
public sealed record CreateReviewOutcomeRequest
{
    /// <summary>Type describing the review conclusion.</summary>
    [Required]
    public string? OutcomeType { get; init; }

    /// <summary>Rationale supporting the review conclusion.</summary>
    [Required]
    public string? Rationale { get; init; }

    /// <summary>Reviewer who recorded the conclusion.</summary>
    [Required]
    public string? Reviewer { get; init; }

    /// <summary>Date and time when the conclusion was recorded.</summary>
    [Required]
    public DateTimeOffset? DecidedAt { get; init; }
}

/// <summary>Review outcome record returned by the API.</summary>
public sealed record ReviewOutcomeResponse(
    Guid Id,
    string OutcomeType,
    string Rationale,
    string Reviewer,
    DateTimeOffset DecidedAt,
    Guid InvestigationId);
