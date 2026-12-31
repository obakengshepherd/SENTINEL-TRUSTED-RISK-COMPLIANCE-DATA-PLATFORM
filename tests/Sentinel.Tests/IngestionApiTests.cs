using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Npgsql;
using Sentinel.Api.Contracts;
using System.Text.Json.Nodes;

namespace Sentinel.Tests;

[Collection("PostgreSQL integration")]
public sealed class IngestionApiTests : IDisposable
{
    private readonly string? _originalConnectionString;
    private readonly NpgsqlDataSource _dataSource;
    private readonly WebApplicationFactory<Program> _factory;
    private readonly HttpClient _client;

    public IngestionApiTests()
    {
        var testConnectionString =
            Environment.GetEnvironmentVariable("SENTINEL_TEST_CONNECTION_STRING");
        if (string.IsNullOrWhiteSpace(testConnectionString))
        {
            throw new InvalidOperationException(
                "Set SENTINEL_TEST_CONNECTION_STRING to a separate local PostgreSQL test database.");
        }

        _originalConnectionString =
            Environment.GetEnvironmentVariable("ConnectionStrings__SentinelDb");
        Environment.SetEnvironmentVariable(
            "ConnectionStrings__SentinelDb",
            testConnectionString);

        _dataSource = NpgsqlDataSource.Create(testConnectionString);
        _factory = new WebApplicationFactory<Program>();
        _client = _factory.CreateClient();
    }

    [Fact]
    public async Task Endpoints_create_and_persist_records_with_generated_ids()
    {
        var sourceRequest = new CreateSourceSystemRequest
        {
            SourceName = "Synthetic Persistence Feed",
            SourceDescription = "Synthetic source used to verify persisted fields."
        };
        var sourceSystem = await CreateSourceSystemAsync(sourceRequest);
        var observedAt = new DateTimeOffset(
            2026, 1, 15, 10, 30, 0, TimeSpan.FromHours(2));
        var indicatorRequest = new CreateRiskIndicatorRequest
        {
            IndicatorType = "synthetic-observation",
            Description = "Synthetic persistence-test indicator.",
            ObservedAt = observedAt,
            SourceSystemId = sourceSystem.Id
        };
        var riskIndicator = await CreateRiskIndicatorAsync(indicatorRequest);
        var createdAt = new DateTimeOffset(
            2026, 1, 15, 10, 35, 0, TimeSpan.FromHours(2));
        var alertRequest = new CreateAlertRequest
        {
            AlertReference = "SYN-PERSISTED-001",
            Description = "Synthetic persistence-test alert.",
            CreatedAt = createdAt,
            Status = "open",
            RiskIndicatorId = riskIndicator.Id
        };
        var alert = await CreateAlertAsync(alertRequest);
        var unlinkedAlertRequest = new CreateAlertRequest
        {
            AlertReference = "SYN-PERSISTED-002",
            Description = "Synthetic persistence-test alert without an indicator.",
            CreatedAt = createdAt,
            Status = "pending"
        };
        var unlinkedAlert = await CreateAlertAsync(unlinkedAlertRequest);

        Assert.NotEqual(Guid.Empty, sourceSystem.Id);
        Assert.NotEqual(Guid.Empty, riskIndicator.Id);
        Assert.NotEqual(Guid.Empty, alert.Id);
        Assert.Equal(sourceSystem.Id, riskIndicator.SourceSystemId);
        Assert.Equal(riskIndicator.Id, alert.RiskIndicatorId);
        Assert.Null(unlinkedAlert.RiskIndicatorId);
        Assert.True(await RecordExistsAsync("source_system", sourceSystem.Id));
        Assert.True(await RecordExistsAsync("risk_indicator", riskIndicator.Id));
        Assert.True(await RecordExistsAsync("alert", alert.Id));
        Assert.True(await RecordExistsAsync("alert", unlinkedAlert.Id));

        await AssertSourceSystemPersistedAsync(sourceSystem.Id, sourceRequest);
        await AssertRiskIndicatorPersistedAsync(riskIndicator.Id, indicatorRequest);
        await AssertAlertPersistedAsync(alert.Id, alertRequest);
        await AssertAlertPersistedAsync(unlinkedAlert.Id, unlinkedAlertRequest);
    }

    [Fact]
    public async Task Invalid_requests_are_rejected_without_persisting_records()
    {
        var sourceSystem = await CreateSourceSystemAsync();
        var sourceCount = await RecordCountAsync("source_system");
        var indicatorCount = await RecordCountAsync("risk_indicator");
        var alertCount = await RecordCountAsync("alert");

        var invalidSource = await _client.PostAsJsonAsync(
            "/api/v1/source-systems",
            new CreateSourceSystemRequest
            {
                SourceName = " ",
                SourceDescription = "Synthetic invalid request."
            });
        var invalidIndicatorId = await _client.PostAsJsonAsync(
            "/api/v1/risk-indicators",
            new CreateRiskIndicatorRequest
            {
                IndicatorType = "synthetic-observation",
                Description = "Synthetic invalid request.",
                ObservedAt = DateTimeOffset.UtcNow,
                SourceSystemId = Guid.Empty
            });
        var invalidAlert = await _client.PostAsJsonAsync(
            "/api/v1/alerts",
            new CreateAlertRequest
            {
                AlertReference = "SYN-INVALID",
                Description = "Synthetic invalid request.",
                CreatedAt = DateTimeOffset.UtcNow,
                Status = " "
            });
        using var malformedTimestamp = new StringContent(
            $$"""
            {
              "indicatorType": "synthetic-observation",
              "description": "Synthetic invalid timestamp.",
              "observedAt": "not-a-timestamp",
              "sourceSystemId": "{{sourceSystem.Id}}"
            }
            """,
            System.Text.Encoding.UTF8,
            "application/json");
        using var malformedUuid = new StringContent(
            $$"""
            {
              "indicatorType": "synthetic-observation",
              "description": "Synthetic invalid identifier.",
              "observedAt": "2026-01-15T10:30:00Z",
              "sourceSystemId": "not-a-uuid"
            }
            """,
            System.Text.Encoding.UTF8,
            "application/json");
        var invalidTimestamp = await _client.PostAsync(
            "/api/v1/risk-indicators",
            malformedTimestamp);
        var invalidUuid = await _client.PostAsync(
            "/api/v1/risk-indicators",
            malformedUuid);

        Assert.Equal(HttpStatusCode.BadRequest, invalidSource.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, invalidIndicatorId.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, invalidAlert.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, invalidTimestamp.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, invalidUuid.StatusCode);
        Assert.Equal(sourceCount, await RecordCountAsync("source_system"));
        Assert.Equal(indicatorCount, await RecordCountAsync("risk_indicator"));
        Assert.Equal(alertCount, await RecordCountAsync("alert"));
    }

    [Fact]
    public async Task Missing_required_references_are_rejected_without_inserting()
    {
        var indicatorCount = await RecordCountAsync("risk_indicator");
        var alertCount = await RecordCountAsync("alert");
        var missingSourceId = Guid.NewGuid();

        var indicatorResponse = await _client.PostAsJsonAsync(
            "/api/v1/risk-indicators",
            new CreateRiskIndicatorRequest
            {
                IndicatorType = "synthetic-observation",
                Description = "Synthetic record with a missing source.",
                ObservedAt = DateTimeOffset.UtcNow,
                SourceSystemId = missingSourceId
            });
        var alertResponse = await _client.PostAsJsonAsync(
            "/api/v1/alerts",
            new CreateAlertRequest
            {
                AlertReference = "SYN-MISSING-INDICATOR",
                Description = "Synthetic record with a missing indicator.",
                CreatedAt = DateTimeOffset.UtcNow,
                Status = "open",
                RiskIndicatorId = Guid.NewGuid()
            });

        Assert.Equal(HttpStatusCode.NotFound, indicatorResponse.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, alertResponse.StatusCode);
        Assert.Equal("application/problem+json",
            indicatorResponse.Content.Headers.ContentType?.MediaType);
        Assert.Equal(indicatorCount, await RecordCountAsync("risk_indicator"));
        Assert.Equal(alertCount, await RecordCountAsync("alert"));
    }

    [Fact]
    public async Task Database_constraints_enforce_required_fields_checks_and_references()
    {
        var sourceSystemId = Guid.NewGuid();
        await ExecuteSqlAsync(
            """
            INSERT INTO sentinel.source_system (id, source_name, source_description)
            VALUES (@id, 'Synthetic constraint source', 'Synthetic test fixture.');
            """,
            ("id", sourceSystemId));

        var riskIndicatorId = Guid.NewGuid();
        await ExecuteSqlAsync(
            """
            INSERT INTO sentinel.risk_indicator (
                id, indicator_type, description, observed_at, source_system_id
            )
            VALUES (
                @id, 'synthetic-observation', 'Synthetic test fixture.',
                @observed_at, @source_system_id
            );
            """,
            ("id", riskIndicatorId),
            ("observed_at", DateTimeOffset.UtcNow),
            ("source_system_id", sourceSystemId));

        var unlinkedAlertId = Guid.NewGuid();
        await ExecuteSqlAsync(
            """
            INSERT INTO sentinel.alert (
                id, alert_reference, description, created_at, status, risk_indicator_id
            )
            VALUES (
                @id, 'SYN-CONSTRAINT-001', 'Synthetic test fixture.',
                @created_at, 'open', NULL
            );
            """,
            ("id", unlinkedAlertId),
            ("created_at", DateTimeOffset.UtcNow));
        Assert.True(await AlertHasNoRiskIndicatorAsync(unlinkedAlertId));
        var sourceCount = await RecordCountAsync("source_system");
        var indicatorCount = await RecordCountAsync("risk_indicator");
        var alertCount = await RecordCountAsync("alert");

        var requiredColumns = new[]
        {
            (Table: "source_system", Column: "id", Id: sourceSystemId),
            (Table: "source_system", Column: "source_name", Id: sourceSystemId),
            (Table: "source_system", Column: "source_description", Id: sourceSystemId),
            (Table: "risk_indicator", Column: "id", Id: riskIndicatorId),
            (Table: "risk_indicator", Column: "indicator_type", Id: riskIndicatorId),
            (Table: "risk_indicator", Column: "description", Id: riskIndicatorId),
            (Table: "risk_indicator", Column: "observed_at", Id: riskIndicatorId),
            (Table: "risk_indicator", Column: "source_system_id", Id: riskIndicatorId),
            (Table: "alert", Column: "id", Id: unlinkedAlertId),
            (Table: "alert", Column: "alert_reference", Id: unlinkedAlertId),
            (Table: "alert", Column: "description", Id: unlinkedAlertId),
            (Table: "alert", Column: "created_at", Id: unlinkedAlertId),
            (Table: "alert", Column: "status", Id: unlinkedAlertId)
        };
        foreach (var (table, column, id) in requiredColumns)
        {
            await AssertSqlStateAsync(
                $"UPDATE sentinel.{table} SET {column} = NULL WHERE id = @id;",
                PostgresErrorCodes.NotNullViolation,
                ("id", id));
        }

        await AssertSqlStateAsync(
            """
            UPDATE sentinel.risk_indicator SET indicator_type = '  ' WHERE id = @id;
            """,
            PostgresErrorCodes.CheckViolation,
            ("id", riskIndicatorId));
        await AssertSqlStateAsync(
            "UPDATE sentinel.alert SET status = '' WHERE id = @id;",
            PostgresErrorCodes.CheckViolation,
            ("id", unlinkedAlertId));

        await AssertSqlStateAsync(
            """
            INSERT INTO sentinel.risk_indicator (
                id, indicator_type, description, observed_at, source_system_id
            )
            VALUES (
                @id, 'synthetic-observation', 'Missing source fixture.',
                @observed_at, @source_system_id
            );
            """,
            PostgresErrorCodes.ForeignKeyViolation,
            ("id", Guid.NewGuid()),
            ("observed_at", DateTimeOffset.UtcNow),
            ("source_system_id", Guid.NewGuid()));
        await AssertSqlStateAsync(
            """
            INSERT INTO sentinel.alert (
                id, alert_reference, description, created_at, status, risk_indicator_id
            )
            VALUES (
                @id, 'SYN-MISSING-REFERENCE', 'Missing indicator fixture.',
                @created_at, 'open', @risk_indicator_id
            );
            """,
            PostgresErrorCodes.ForeignKeyViolation,
            ("id", Guid.NewGuid()),
            ("created_at", DateTimeOffset.UtcNow),
            ("risk_indicator_id", Guid.NewGuid()));

        Assert.Equal(sourceCount, await RecordCountAsync("source_system"));
        Assert.Equal(indicatorCount, await RecordCountAsync("risk_indicator"));
        Assert.Equal(alertCount, await RecordCountAsync("alert"));
    }

    [Fact]
    public async Task Missing_null_and_blank_required_values_do_not_create_records()
    {
        var sourceSystem = await CreateSourceSystemAsync();
        var sourceCount = await RecordCountAsync("source_system");
        var indicatorCount = await RecordCountAsync("risk_indicator");
        var alertCount = await RecordCountAsync("alert");
        var requests = new[]
        {
            (
                Route: "/api/v1/source-systems",
                Payload: new JsonObject
                {
                    ["sourceName"] = "Synthetic validation feed",
                    ["sourceDescription"] = "Synthetic required-value validation."
                },
                RequiredProperties: new[] { "sourceName", "sourceDescription" }
            ),
            (
                Route: "/api/v1/risk-indicators",
                Payload: new JsonObject
                {
                    ["indicatorType"] = "synthetic-observation",
                    ["description"] = "Synthetic required-value validation.",
                    ["observedAt"] = "2026-01-15T10:30:00Z",
                    ["sourceSystemId"] = sourceSystem.Id.ToString()
                },
                RequiredProperties: new[]
                {
                    "indicatorType", "description", "observedAt", "sourceSystemId"
                }
            ),
            (
                Route: "/api/v1/alerts",
                Payload: new JsonObject
                {
                    ["alertReference"] = "SYN-VALIDATION-001",
                    ["description"] = "Synthetic required-value validation.",
                    ["createdAt"] = "2026-01-15T10:30:00Z",
                    ["status"] = "open"
                },
                RequiredProperties: new[]
                {
                    "alertReference", "description", "createdAt", "status"
                }
            )
        };

        foreach (var (route, payload, requiredProperties) in requests)
        {
            foreach (var property in requiredProperties)
            {
                var missing = payload.DeepClone().AsObject();
                missing.Remove(property);
                await AssertBadRequestAsync(route, missing);

                var nullValue = payload.DeepClone().AsObject();
                nullValue[property] = null;
                await AssertBadRequestAsync(route, nullValue);

                var blank = payload.DeepClone().AsObject();
                blank[property] = " ";
                await AssertBadRequestAsync(route, blank);
            }
        }

        Assert.Equal(sourceCount, await RecordCountAsync("source_system"));
        Assert.Equal(indicatorCount, await RecordCountAsync("risk_indicator"));
        Assert.Equal(alertCount, await RecordCountAsync("alert"));
    }

    [Fact]
    public async Task Repeated_submissions_create_separate_records()
    {
        var sourceRequest = new CreateSourceSystemRequest
        {
            SourceName = "Repeated Synthetic Feed",
            SourceDescription = "Identical repeated-submission test payload."
        };
        var firstSource = await CreateSourceSystemAsync(sourceRequest);
        var secondSource = await CreateSourceSystemAsync(sourceRequest);

        var indicatorRequest = new CreateRiskIndicatorRequest
        {
            IndicatorType = "synthetic-observation",
            Description = "Identical repeated-submission test payload.",
            ObservedAt = new DateTimeOffset(2026, 1, 15, 10, 30, 0, TimeSpan.Zero),
            SourceSystemId = firstSource.Id
        };
        var firstIndicator = await CreateRiskIndicatorAsync(indicatorRequest);
        var secondIndicator = await CreateRiskIndicatorAsync(indicatorRequest);

        var alertRequest = new CreateAlertRequest
        {
            AlertReference = "SYN-REPEATED-001",
            Description = "Identical repeated-submission test payload.",
            CreatedAt = new DateTimeOffset(2026, 1, 15, 10, 35, 0, TimeSpan.Zero),
            Status = "open",
            RiskIndicatorId = firstIndicator.Id
        };
        var firstAlert = await CreateAlertAsync(alertRequest);
        var secondAlert = await CreateAlertAsync(alertRequest);

        Assert.NotEqual(Guid.Empty, firstSource.Id);
        Assert.NotEqual(Guid.Empty, secondSource.Id);
        Assert.NotEqual(Guid.Empty, firstIndicator.Id);
        Assert.NotEqual(Guid.Empty, secondIndicator.Id);
        Assert.NotEqual(Guid.Empty, firstAlert.Id);
        Assert.NotEqual(Guid.Empty, secondAlert.Id);
        Assert.NotEqual(firstSource.Id, secondSource.Id);
        Assert.NotEqual(firstIndicator.Id, secondIndicator.Id);
        Assert.NotEqual(firstAlert.Id, secondAlert.Id);
        Assert.True(await RecordExistsAsync("source_system", firstSource.Id));
        Assert.True(await RecordExistsAsync("source_system", secondSource.Id));
        Assert.True(await RecordExistsAsync("risk_indicator", firstIndicator.Id));
        Assert.True(await RecordExistsAsync("risk_indicator", secondIndicator.Id));
        Assert.True(await RecordExistsAsync("alert", firstAlert.Id));
        Assert.True(await RecordExistsAsync("alert", secondAlert.Id));
    }

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
        _dataSource.Dispose();
        Environment.SetEnvironmentVariable(
            "ConnectionStrings__SentinelDb",
            _originalConnectionString);
    }

    private Task<SourceSystemResponse> CreateSourceSystemAsync() =>
        CreateSourceSystemAsync(new CreateSourceSystemRequest
        {
            SourceName = "Synthetic Demonstration Feed",
            SourceDescription = "Synthetic local integration test source."
        });

    private async Task<SourceSystemResponse> CreateSourceSystemAsync(
        CreateSourceSystemRequest request)
    {
        var response = await _client.PostAsJsonAsync(
            "/api/v1/source-systems",
            request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var sourceSystem = await ReadResponseAsync<SourceSystemResponse>(response);
        Assert.Equal(
            $"/api/v1/source-systems/{sourceSystem.Id}",
            response.Headers.Location?.ToString());
        return sourceSystem;
    }

    private Task<RiskIndicatorResponse> CreateRiskIndicatorAsync(Guid sourceSystemId) =>
        CreateRiskIndicatorAsync(new CreateRiskIndicatorRequest
        {
            IndicatorType = "synthetic-observation",
            Description = "Synthetic integration test observation.",
            ObservedAt = DateTimeOffset.UtcNow,
            SourceSystemId = sourceSystemId
        });

    private async Task<RiskIndicatorResponse> CreateRiskIndicatorAsync(
        CreateRiskIndicatorRequest request)
    {
        var response = await _client.PostAsJsonAsync(
            "/api/v1/risk-indicators",
            request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var riskIndicator = await ReadResponseAsync<RiskIndicatorResponse>(response);
        Assert.Equal(
            $"/api/v1/risk-indicators/{riskIndicator.Id}",
            response.Headers.Location?.ToString());
        return riskIndicator;
    }

    private Task<AlertResponse> CreateAlertAsync(Guid? riskIndicatorId) =>
        CreateAlertAsync(new CreateAlertRequest
        {
            AlertReference = "SYN-ALERT-TEST",
            Description = "Synthetic integration test alert.",
            CreatedAt = DateTimeOffset.UtcNow,
            Status = "open",
            RiskIndicatorId = riskIndicatorId
        });

    private async Task<AlertResponse> CreateAlertAsync(CreateAlertRequest request)
    {
        var response = await _client.PostAsJsonAsync(
            "/api/v1/alerts",
            request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var alert = await ReadResponseAsync<AlertResponse>(response);
        Assert.Equal(
            $"/api/v1/alerts/{alert.Id}",
            response.Headers.Location?.ToString());
        return alert;
    }

    private static async Task<TResponse> ReadResponseAsync<TResponse>(
        HttpResponseMessage response)
    {
        var body = await response.Content.ReadFromJsonAsync<TResponse>();
        Assert.NotNull(body);
        return body;
    }

    private async Task AssertSourceSystemPersistedAsync(
        Guid id,
        CreateSourceSystemRequest request)
    {
        await using var connection = await _dataSource.OpenConnectionAsync();
        await using var command = new NpgsqlCommand(
            """
            SELECT id, source_name, source_description
            FROM sentinel.source_system WHERE id = @id;
            """,
            connection);
        command.Parameters.AddWithValue("id", id);

        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal(id, reader.GetGuid(0));
        Assert.Equal(request.SourceName, reader.GetString(1));
        Assert.Equal(request.SourceDescription, reader.GetString(2));
    }

    private async Task AssertRiskIndicatorPersistedAsync(
        Guid id,
        CreateRiskIndicatorRequest request)
    {
        await using var connection = await _dataSource.OpenConnectionAsync();
        await using var command = new NpgsqlCommand(
            """
            SELECT id, indicator_type, description, observed_at, source_system_id
            FROM sentinel.risk_indicator WHERE id = @id;
            """,
            connection);
        command.Parameters.AddWithValue("id", id);

        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal(id, reader.GetGuid(0));
        Assert.Equal(request.IndicatorType, reader.GetString(1));
        Assert.Equal(request.Description, reader.GetString(2));
        Assert.Equal(
            request.ObservedAt!.Value.ToUniversalTime().UtcDateTime,
            reader.GetDateTime(3));
        Assert.Equal(request.SourceSystemId, reader.GetGuid(4));
    }

    private async Task AssertAlertPersistedAsync(
        Guid id,
        CreateAlertRequest request)
    {
        await using var connection = await _dataSource.OpenConnectionAsync();
        await using var command = new NpgsqlCommand(
            """
            SELECT id, alert_reference, description, created_at, status, risk_indicator_id
            FROM sentinel.alert WHERE id = @id;
            """,
            connection);
        command.Parameters.AddWithValue("id", id);

        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal(id, reader.GetGuid(0));
        Assert.Equal(request.AlertReference, reader.GetString(1));
        Assert.Equal(request.Description, reader.GetString(2));
        Assert.Equal(
            request.CreatedAt!.Value.ToUniversalTime().UtcDateTime,
            reader.GetDateTime(3));
        Assert.Equal(request.Status, reader.GetString(4));
        var persistedRiskIndicatorId =
            reader.IsDBNull(5) ? (Guid?)null : reader.GetGuid(5);
        Assert.Equal(request.RiskIndicatorId, persistedRiskIndicatorId);
    }

    private async Task AssertBadRequestAsync(string route, JsonObject payload)
    {
        using var response = await _client.PostAsJsonAsync(route, payload);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private async Task ExecuteSqlAsync(
        string sql,
        params (string Name, object Value)[] parameters)
    {
        await using var connection = await _dataSource.OpenConnectionAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        await command.ExecuteNonQueryAsync();
    }

    private async Task AssertSqlStateAsync(
        string sql,
        string expectedSqlState,
        params (string Name, object Value)[] parameters)
    {
        await using var connection = await _dataSource.OpenConnectionAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        var exception = await Assert.ThrowsAsync<PostgresException>(async () =>
        {
            await command.ExecuteNonQueryAsync();
        });
        Assert.Equal(expectedSqlState, exception.SqlState);
    }

    private async Task<bool> AlertHasNoRiskIndicatorAsync(Guid alertId)
    {
        await using var connection = await _dataSource.OpenConnectionAsync();
        await using var command = new NpgsqlCommand(
            """
            SELECT risk_indicator_id IS NULL
            FROM sentinel.alert
            WHERE id = @id;
            """,
            connection);
        command.Parameters.AddWithValue("id", alertId);
        return (bool)(await command.ExecuteScalarAsync()
            ?? throw new InvalidOperationException("The alert null-link query returned no result."));
    }

    private async Task<int> RecordCountAsync(string tableName)
    {
        await using var connection = await _dataSource.OpenConnectionAsync();
        await using var command = new NpgsqlCommand(
            $"SELECT COUNT(*) FROM sentinel.{tableName};",
            connection);
        return Convert.ToInt32(await command.ExecuteScalarAsync());
    }

    private async Task<bool> RecordExistsAsync(string tableName, Guid id)
    {
        await using var connection = await _dataSource.OpenConnectionAsync();
        await using var command = new NpgsqlCommand(
            $"SELECT EXISTS (SELECT 1 FROM sentinel.{tableName} WHERE id = @id);",
            connection);
        command.Parameters.AddWithValue("id", id);
        return (bool)(await command.ExecuteScalarAsync()
            ?? throw new InvalidOperationException("The record existence query returned no result."));
    }
}
