using System.Data;
using Npgsql;
using NpgsqlTypes;
using Sentinel.Api.Contracts;

namespace Sentinel.Services;

public sealed class IngestionService(NpgsqlDataSource dataSource) : IIngestionService
{
    public async Task<SourceSystemResponse> CreateSourceSystemAsync(
        CreateSourceSystemRequest request,
        CancellationToken cancellationToken)
    {
        var response = new SourceSystemResponse(
            Guid.NewGuid(),
            request.SourceName!,
            request.SourceDescription!);

        await using var connection =
            await dataSource.OpenConnectionAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            """
            INSERT INTO sentinel.source_system (id, source_name, source_description)
            VALUES (@id, @source_name, @source_description);
            """,
            connection);
        command.Parameters.AddWithValue("id", response.Id);
        command.Parameters.AddWithValue("source_name", response.SourceName);
        command.Parameters.AddWithValue(
            "source_description",
            response.SourceDescription);
        await command.ExecuteNonQueryAsync(cancellationToken);

        return response;
    }

    public async Task<RiskIndicatorResponse?> CreateRiskIndicatorAsync(
        CreateRiskIndicatorRequest request,
        CancellationToken cancellationToken)
    {
        var observedAt = request.ObservedAt!.Value.ToUniversalTime();
        var response = new RiskIndicatorResponse(
            Guid.NewGuid(),
            request.IndicatorType!,
            request.Description!,
            observedAt,
            request.SourceSystemId!.Value);

        try
        {
            await using var connection =
                await dataSource.OpenConnectionAsync(cancellationToken);
            await using var command = new NpgsqlCommand(
                """
                INSERT INTO sentinel.risk_indicator (
                    id, indicator_type, description, observed_at, source_system_id
                )
                VALUES (@id, @indicator_type, @description, @observed_at, @source_system_id);
                """,
                connection);
            command.Parameters.AddWithValue("id", response.Id);
            command.Parameters.AddWithValue("indicator_type", response.IndicatorType);
            command.Parameters.AddWithValue("description", response.Description);
            command.Parameters.AddWithValue(
                "observed_at",
                NpgsqlDbType.TimestampTz,
                response.ObservedAt);
            command.Parameters.AddWithValue(
                "source_system_id",
                response.SourceSystemId);
            await command.ExecuteNonQueryAsync(cancellationToken);
            return response;
        }
        catch (PostgresException exception)
            when (exception.SqlState == PostgresErrorCodes.ForeignKeyViolation)
        {
            return null;
        }
    }

    public async Task<AlertResponse?> CreateAlertAsync(
        CreateAlertRequest request,
        CancellationToken cancellationToken)
    {
        var createdAt = request.CreatedAt!.Value.ToUniversalTime();
        var response = new AlertResponse(
            Guid.NewGuid(),
            request.AlertReference!,
            request.Description!,
            createdAt,
            request.Status!,
            request.RiskIndicatorId);

        try
        {
            await using var connection =
                await dataSource.OpenConnectionAsync(cancellationToken);
            await using var command = new NpgsqlCommand(
                """
                INSERT INTO sentinel.alert (
                    id, alert_reference, description, created_at, status, risk_indicator_id
                )
                VALUES (
                    @id, @alert_reference, @description, @created_at, @status, @risk_indicator_id
                );
                """,
                connection);
            command.Parameters.AddWithValue("id", response.Id);
            command.Parameters.AddWithValue("alert_reference", response.AlertReference);
            command.Parameters.AddWithValue("description", response.Description);
            command.Parameters.AddWithValue(
                "created_at",
                NpgsqlDbType.TimestampTz,
                response.CreatedAt);
            command.Parameters.AddWithValue("status", response.Status);
            command.Parameters.AddWithValue(
                "risk_indicator_id",
                NpgsqlDbType.Uuid,
                (object?)response.RiskIndicatorId ?? DBNull.Value);
            await command.ExecuteNonQueryAsync(cancellationToken);
            return response;
        }
        catch (PostgresException exception)
            when (exception.SqlState == PostgresErrorCodes.ForeignKeyViolation)
        {
            return null;
        }
    }

    public Task<PagedResponse<SourceSystemResponse>> GetSourceSystemsAsync(
        string? sourceName,
        int limit,
        int offset,
        CancellationToken cancellationToken)
    {
        const string whereClause =
            "WHERE (@source_name IS NULL OR source_name ILIKE @source_name_pattern)";
        var pattern = sourceName is null ? null : $"%{sourceName}%";

        return ReadPageAsync(
            $"SELECT COUNT(*) FROM sentinel.source_system {whereClause};",
            $"""
            SELECT id, source_name, source_description
            FROM sentinel.source_system
            {whereClause}
            ORDER BY source_name ASC, id ASC
            LIMIT @limit OFFSET @offset;
            """,
            command =>
            {
                AddNullableText(command, "source_name", sourceName);
                AddNullableText(command, "source_name_pattern", pattern);
            },
            limit,
            offset,
            reader => new SourceSystemResponse(
                reader.GetGuid(0),
                reader.GetString(1),
                reader.GetString(2)),
            cancellationToken);
    }

    public async Task<SourceSystemResponse?> GetSourceSystemByIdAsync(
        Guid id,
        CancellationToken cancellationToken)
    {
        await using var connection =
            await dataSource.OpenConnectionAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            """
            SELECT id, source_name, source_description
            FROM sentinel.source_system
            WHERE id = @id;
            """,
            connection);
        command.Parameters.AddWithValue("id", NpgsqlDbType.Uuid, id);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? new SourceSystemResponse(
                reader.GetGuid(0),
                reader.GetString(1),
                reader.GetString(2))
            : null;
    }

    public Task<PagedResponse<RiskIndicatorResponse>> GetRiskIndicatorsAsync(
        Guid? sourceSystemId,
        string? indicatorType,
        int limit,
        int offset,
        CancellationToken cancellationToken)
    {
        const string whereClause = """
            WHERE (@source_system_id IS NULL OR source_system_id = @source_system_id)
              AND (@indicator_type IS NULL OR indicator_type ILIKE @indicator_type_pattern)
            """;
        var pattern = indicatorType is null ? null : $"%{indicatorType}%";

        return ReadPageAsync(
            $"SELECT COUNT(*) FROM sentinel.risk_indicator {whereClause};",
            $"""
            SELECT id, indicator_type, description, observed_at, source_system_id
            FROM sentinel.risk_indicator
            {whereClause}
            ORDER BY observed_at DESC, id ASC
            LIMIT @limit OFFSET @offset;
            """,
            command =>
            {
                AddNullableUuid(command, "source_system_id", sourceSystemId);
                AddNullableText(command, "indicator_type", indicatorType);
                AddNullableText(command, "indicator_type_pattern", pattern);
            },
            limit,
            offset,
            reader => new RiskIndicatorResponse(
                reader.GetGuid(0),
                reader.GetString(1),
                reader.GetString(2),
                new DateTimeOffset(reader.GetDateTime(3)),
                reader.GetGuid(4)),
            cancellationToken);
    }

    public async Task<RiskIndicatorResponse?> GetRiskIndicatorByIdAsync(
        Guid id,
        CancellationToken cancellationToken)
    {
        await using var connection =
            await dataSource.OpenConnectionAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            """
            SELECT id, indicator_type, description, observed_at, source_system_id
            FROM sentinel.risk_indicator
            WHERE id = @id;
            """,
            connection);
        command.Parameters.AddWithValue("id", NpgsqlDbType.Uuid, id);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? new RiskIndicatorResponse(
                reader.GetGuid(0),
                reader.GetString(1),
                reader.GetString(2),
                new DateTimeOffset(reader.GetDateTime(3)),
                reader.GetGuid(4))
            : null;
    }

    public Task<PagedResponse<AlertResponse>> GetAlertsAsync(
        string? status,
        Guid? riskIndicatorId,
        int limit,
        int offset,
        CancellationToken cancellationToken)
    {
        const string whereClause = """
            WHERE (@status IS NULL OR status ILIKE @status_pattern)
              AND (@risk_indicator_id IS NULL OR risk_indicator_id = @risk_indicator_id)
            """;
        var pattern = status is null ? null : $"%{status}%";

        return ReadPageAsync(
            $"SELECT COUNT(*) FROM sentinel.alert {whereClause};",
            $"""
            SELECT id, alert_reference, description, created_at, status, risk_indicator_id
            FROM sentinel.alert
            {whereClause}
            ORDER BY created_at DESC, id ASC
            LIMIT @limit OFFSET @offset;
            """,
            command =>
            {
                AddNullableText(command, "status", status);
                AddNullableText(command, "status_pattern", pattern);
                AddNullableUuid(command, "risk_indicator_id", riskIndicatorId);
            },
            limit,
            offset,
            reader => new AlertResponse(
                reader.GetGuid(0),
                reader.GetString(1),
                reader.GetString(2),
                new DateTimeOffset(reader.GetDateTime(3)),
                reader.GetString(4),
                reader.IsDBNull(5) ? null : reader.GetGuid(5)),
            cancellationToken);
    }

    public async Task<AlertResponse?> GetAlertByIdAsync(
        Guid id,
        CancellationToken cancellationToken)
    {
        await using var connection =
            await dataSource.OpenConnectionAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            """
            SELECT id, alert_reference, description, created_at, status, risk_indicator_id
            FROM sentinel.alert
            WHERE id = @id;
            """,
            connection);
        command.Parameters.AddWithValue("id", NpgsqlDbType.Uuid, id);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? new AlertResponse(
                reader.GetGuid(0),
                reader.GetString(1),
                reader.GetString(2),
                new DateTimeOffset(reader.GetDateTime(3)),
                reader.GetString(4),
                reader.IsDBNull(5) ? null : reader.GetGuid(5))
            : null;
    }

    public async Task<InvestigationResponse?> CreateInvestigationAsync(
        CreateInvestigationRequest request,
        CancellationToken cancellationToken)
    {
        var response = new InvestigationResponse(
            Guid.NewGuid(),
            request.Reference!,
            request.AssignedReviewer!,
            request.Status!,
            request.OpenedAt!.Value.ToUniversalTime(),
            request.AlertId);

        try
        {
            await using var connection =
                await dataSource.OpenConnectionAsync(cancellationToken);
            await using var command = new NpgsqlCommand(
                """
                INSERT INTO sentinel.investigation (
                    id, reference, assigned_reviewer, status, opened_at, alert_id
                )
                VALUES (
                    @id, @reference, @assigned_reviewer, @status, @opened_at, @alert_id
                );
                """,
                connection);
            command.Parameters.AddWithValue("id", response.Id);
            command.Parameters.AddWithValue("reference", response.Reference);
            command.Parameters.AddWithValue(
                "assigned_reviewer",
                response.AssignedReviewer);
            command.Parameters.AddWithValue("status", response.Status);
            command.Parameters.AddWithValue(
                "opened_at",
                NpgsqlDbType.TimestampTz,
                response.OpenedAt);
            command.Parameters.AddWithValue(
                "alert_id",
                NpgsqlDbType.Uuid,
                (object?)response.AlertId ?? DBNull.Value);
            await command.ExecuteNonQueryAsync(cancellationToken);
            return response;
        }
        catch (PostgresException exception)
            when (exception.SqlState == PostgresErrorCodes.ForeignKeyViolation)
        {
            return null;
        }
    }

    public Task<PagedResponse<InvestigationResponse>> GetInvestigationsAsync(
        int limit,
        int offset,
        CancellationToken cancellationToken) =>
        ReadPageAsync(
            "SELECT COUNT(*) FROM sentinel.investigation;",
            """
            SELECT id, reference, assigned_reviewer, status, opened_at, alert_id
            FROM sentinel.investigation
            ORDER BY opened_at DESC, id ASC
            LIMIT @limit OFFSET @offset;
            """,
            _ => { },
            limit,
            offset,
            reader => new InvestigationResponse(
                reader.GetGuid(0),
                reader.GetString(1),
                reader.GetString(2),
                reader.GetString(3),
                new DateTimeOffset(reader.GetDateTime(4)),
                reader.IsDBNull(5) ? null : reader.GetGuid(5)),
            cancellationToken);

    public async Task<InvestigationResponse?> GetInvestigationByIdAsync(
        Guid id,
        CancellationToken cancellationToken)
    {
        await using var connection =
            await dataSource.OpenConnectionAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            """
            SELECT id, reference, assigned_reviewer, status, opened_at, alert_id
            FROM sentinel.investigation
            WHERE id = @id;
            """,
            connection);
        command.Parameters.AddWithValue("id", NpgsqlDbType.Uuid, id);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? new InvestigationResponse(
                reader.GetGuid(0),
                reader.GetString(1),
                reader.GetString(2),
                reader.GetString(3),
                new DateTimeOffset(reader.GetDateTime(4)),
                reader.IsDBNull(5) ? null : reader.GetGuid(5))
            : null;
    }

    public async Task<EvidenceResponse?> CreateEvidenceAsync(
        Guid investigationId,
        CreateEvidenceRequest request,
        CancellationToken cancellationToken)
    {
        var response = new EvidenceResponse(
            Guid.NewGuid(),
            request.EvidenceType!,
            request.Description!,
            request.SourceReference!,
            request.RecordedAt!.Value.ToUniversalTime(),
            investigationId);

        try
        {
            await using var connection =
                await dataSource.OpenConnectionAsync(cancellationToken);
            await using var command = new NpgsqlCommand(
                """
                INSERT INTO sentinel.evidence (
                    id, evidence_type, description, source_reference,
                    recorded_at, investigation_id
                )
                VALUES (
                    @id, @evidence_type, @description, @source_reference,
                    @recorded_at, @investigation_id
                );
                """,
                connection);
            command.Parameters.AddWithValue("id", response.Id);
            command.Parameters.AddWithValue("evidence_type", response.EvidenceType);
            command.Parameters.AddWithValue("description", response.Description);
            command.Parameters.AddWithValue(
                "source_reference",
                response.SourceReference);
            command.Parameters.AddWithValue(
                "recorded_at",
                NpgsqlDbType.TimestampTz,
                response.RecordedAt);
            command.Parameters.AddWithValue(
                "investigation_id",
                NpgsqlDbType.Uuid,
                response.InvestigationId);
            await command.ExecuteNonQueryAsync(cancellationToken);
            return response;
        }
        catch (PostgresException exception)
            when (exception.SqlState == PostgresErrorCodes.ForeignKeyViolation)
        {
            return null;
        }
    }

    public async Task<PagedResponse<EvidenceResponse>?> GetEvidenceForInvestigationAsync(
        Guid investigationId,
        int limit,
        int offset,
        CancellationToken cancellationToken)
    {
        if (!await InvestigationExistsAsync(investigationId, cancellationToken))
        {
            return null;
        }

        return await ReadPageAsync(
            """
            SELECT COUNT(*) FROM sentinel.evidence
            WHERE investigation_id = @investigation_id;
            """,
            """
            SELECT id, evidence_type, description, source_reference,
                   recorded_at, investigation_id
            FROM sentinel.evidence
            WHERE investigation_id = @investigation_id
            ORDER BY recorded_at DESC, id ASC
            LIMIT @limit OFFSET @offset;
            """,
            command => command.Parameters.AddWithValue(
                "investigation_id",
                NpgsqlDbType.Uuid,
                investigationId),
            limit,
            offset,
            reader => new EvidenceResponse(
                reader.GetGuid(0),
                reader.GetString(1),
                reader.GetString(2),
                reader.GetString(3),
                new DateTimeOffset(reader.GetDateTime(4)),
                reader.GetGuid(5)),
            cancellationToken);
    }

    public async Task<EvidenceResponse?> GetEvidenceByIdAsync(
        Guid id,
        CancellationToken cancellationToken)
    {
        await using var connection =
            await dataSource.OpenConnectionAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            """
            SELECT id, evidence_type, description, source_reference,
                   recorded_at, investigation_id
            FROM sentinel.evidence
            WHERE id = @id;
            """,
            connection);
        command.Parameters.AddWithValue("id", NpgsqlDbType.Uuid, id);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? new EvidenceResponse(
                reader.GetGuid(0),
                reader.GetString(1),
                reader.GetString(2),
                reader.GetString(3),
                new DateTimeOffset(reader.GetDateTime(4)),
                reader.GetGuid(5))
            : null;
    }

    public async Task<ReviewOutcomeResponse?> CreateReviewOutcomeAsync(
        Guid investigationId,
        CreateReviewOutcomeRequest request,
        CancellationToken cancellationToken)
    {
        var response = new ReviewOutcomeResponse(
            Guid.NewGuid(),
            request.OutcomeType!,
            request.Rationale!,
            request.Reviewer!,
            request.DecidedAt!.Value.ToUniversalTime(),
            investigationId);

        try
        {
            await using var connection =
                await dataSource.OpenConnectionAsync(cancellationToken);
            await using var command = new NpgsqlCommand(
                """
                INSERT INTO sentinel.review_outcome (
                    id, outcome_type, rationale, reviewer, decided_at, investigation_id
                )
                VALUES (
                    @id, @outcome_type, @rationale, @reviewer, @decided_at, @investigation_id
                );
                """,
                connection);
            command.Parameters.AddWithValue("id", response.Id);
            command.Parameters.AddWithValue("outcome_type", response.OutcomeType);
            command.Parameters.AddWithValue("rationale", response.Rationale);
            command.Parameters.AddWithValue("reviewer", response.Reviewer);
            command.Parameters.AddWithValue(
                "decided_at",
                NpgsqlDbType.TimestampTz,
                response.DecidedAt);
            command.Parameters.AddWithValue(
                "investigation_id",
                NpgsqlDbType.Uuid,
                response.InvestigationId);
            await command.ExecuteNonQueryAsync(cancellationToken);
            return response;
        }
        catch (PostgresException exception)
            when (exception.SqlState == PostgresErrorCodes.ForeignKeyViolation)
        {
            return null;
        }
    }

    public async Task<PagedResponse<ReviewOutcomeResponse>?> GetOutcomesForInvestigationAsync(
        Guid investigationId,
        int limit,
        int offset,
        CancellationToken cancellationToken)
    {
        if (!await InvestigationExistsAsync(investigationId, cancellationToken))
        {
            return null;
        }

        return await ReadPageAsync(
            """
            SELECT COUNT(*) FROM sentinel.review_outcome
            WHERE investigation_id = @investigation_id;
            """,
            """
            SELECT id, outcome_type, rationale, reviewer, decided_at,
                   investigation_id
            FROM sentinel.review_outcome
            WHERE investigation_id = @investigation_id
            ORDER BY decided_at DESC, id ASC
            LIMIT @limit OFFSET @offset;
            """,
            command => command.Parameters.AddWithValue(
                "investigation_id",
                NpgsqlDbType.Uuid,
                investigationId),
            limit,
            offset,
            reader => new ReviewOutcomeResponse(
                reader.GetGuid(0),
                reader.GetString(1),
                reader.GetString(2),
                reader.GetString(3),
                new DateTimeOffset(reader.GetDateTime(4)),
                reader.GetGuid(5)),
            cancellationToken);
    }

    public async Task<ReviewOutcomeResponse?> GetReviewOutcomeByIdAsync(
        Guid id,
        CancellationToken cancellationToken)
    {
        await using var connection =
            await dataSource.OpenConnectionAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            """
            SELECT id, outcome_type, rationale, reviewer, decided_at,
                   investigation_id
            FROM sentinel.review_outcome
            WHERE id = @id;
            """,
            connection);
        command.Parameters.AddWithValue("id", NpgsqlDbType.Uuid, id);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? new ReviewOutcomeResponse(
                reader.GetGuid(0),
                reader.GetString(1),
                reader.GetString(2),
                reader.GetString(3),
                new DateTimeOffset(reader.GetDateTime(4)),
                reader.GetGuid(5))
            : null;
    }

    private async Task<bool> InvestigationExistsAsync(
        Guid investigationId,
        CancellationToken cancellationToken)
    {
        await using var connection =
            await dataSource.OpenConnectionAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            """
            SELECT EXISTS (
                SELECT 1 FROM sentinel.investigation WHERE id = @id
            );
            """,
            connection);
        command.Parameters.AddWithValue("id", NpgsqlDbType.Uuid, investigationId);
        return (bool)(await command.ExecuteScalarAsync(cancellationToken)
            ?? throw new InvalidOperationException(
                "The investigation existence query returned no result."));
    }

    private async Task<PagedResponse<T>> ReadPageAsync<T>(
        string countSql,
        string pageSql,
        Action<NpgsqlCommand> addFilterParameters,
        int limit,
        int offset,
        Func<NpgsqlDataReader, T> map,
        CancellationToken cancellationToken)
    {
        await using var connection =
            await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(
            IsolationLevel.RepeatableRead,
            cancellationToken);

        long totalCount;
        await using (var countCommand = new NpgsqlCommand(countSql, connection, transaction))
        {
            addFilterParameters(countCommand);
            totalCount = (long)(await countCommand.ExecuteScalarAsync(cancellationToken)
                ?? throw new InvalidOperationException("The count query returned no result."));
        }

        var items = new List<T>();
        await using (var pageCommand = new NpgsqlCommand(pageSql, connection, transaction))
        {
            addFilterParameters(pageCommand);
            pageCommand.Parameters.AddWithValue("limit", NpgsqlDbType.Integer, limit);
            pageCommand.Parameters.AddWithValue("offset", NpgsqlDbType.Integer, offset);

            await using var reader = await pageCommand.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                items.Add(map(reader));
            }
        }

        await transaction.CommitAsync(cancellationToken);
        return new PagedResponse<T>(items, limit, offset, totalCount);
    }

    private static void AddNullableText(
        NpgsqlCommand command,
        string name,
        string? value)
    {
        command.Parameters.AddWithValue(
            name,
            NpgsqlDbType.Text,
            (object?)value ?? DBNull.Value);
    }

    private static void AddNullableUuid(
        NpgsqlCommand command,
        string name,
        Guid? value)
    {
        command.Parameters.AddWithValue(
            name,
            NpgsqlDbType.Uuid,
            (object?)value ?? DBNull.Value);
    }
}
