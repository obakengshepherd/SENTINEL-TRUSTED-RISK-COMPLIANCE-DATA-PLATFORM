using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Npgsql;
using Sentinel.Api.Contracts;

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
        var sourceSystem = await CreateSourceSystemAsync();
        var riskIndicator = await CreateRiskIndicatorAsync(sourceSystem.Id);
        var alert = await CreateAlertAsync(riskIndicator.Id);
        var unlinkedAlert = await CreateAlertAsync((Guid?)null);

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
