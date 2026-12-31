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
}
