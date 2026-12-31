using System.ComponentModel.DataAnnotations;

namespace Sentinel.Api.Contracts;

/// <summary>Payload for creating a source system.</summary>
public sealed record CreateSourceSystemRequest
{
    /// <summary>Name identifying the originating system.</summary>
    [Required]
    public string? SourceName { get; init; }

    /// <summary>Description of the originating system.</summary>
    [Required]
    public string? SourceDescription { get; init; }
}

/// <summary>Payload for creating a risk indicator.</summary>
public sealed record CreateRiskIndicatorRequest
{
    /// <summary>Type describing the observed indicator.</summary>
    [Required]
    public string? IndicatorType { get; init; }

    /// <summary>Text describing the observed signal.</summary>
    [Required]
    public string? Description { get; init; }

    /// <summary>Date and time when the signal was observed.</summary>
    [Required]
    public DateTimeOffset? ObservedAt { get; init; }

    /// <summary>Identifier of the source system that provided the signal.</summary>
    [Required]
    public Guid? SourceSystemId { get; init; }
}

/// <summary>Payload for creating an alert.</summary>
public sealed record CreateAlertRequest
{
    /// <summary>Reference identifying the alert.</summary>
    [Required]
    public string? AlertReference { get; init; }

    /// <summary>Description of the item raised for attention.</summary>
    [Required]
    public string? Description { get; init; }

    /// <summary>Date and time when the alert was created.</summary>
    [Required]
    public DateTimeOffset? CreatedAt { get; init; }

    /// <summary>Status describing the alert.</summary>
    [Required]
    public string? Status { get; init; }

    /// <summary>Optional identifier of a related risk indicator.</summary>
    public Guid? RiskIndicatorId { get; init; }
}

/// <summary>Source system record returned by the API.</summary>
public sealed record SourceSystemResponse(
    Guid Id,
    string SourceName,
    string SourceDescription);

/// <summary>Risk indicator record returned by the API.</summary>
public sealed record RiskIndicatorResponse(
    Guid Id,
    string IndicatorType,
    string Description,
    DateTimeOffset ObservedAt,
    Guid SourceSystemId);

/// <summary>Alert record returned by the API.</summary>
public sealed record AlertResponse(
    Guid Id,
    string AlertReference,
    string Description,
    DateTimeOffset CreatedAt,
    string Status,
    Guid? RiskIndicatorId);

/// <summary>A paginated collection of records matching a retrieval request.</summary>
public sealed record PagedResponse<T>(
    IReadOnlyList<T> Items,
    int Limit,
    int Offset,
    long TotalCount);
