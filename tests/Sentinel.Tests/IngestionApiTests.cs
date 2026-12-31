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

    [Fact]
    public async Task Get_endpoints_return_records_and_report_missing_records()
    {
        var sourceSystem = await CreateSourceSystemAsync();
        var riskIndicator = await CreateRiskIndicatorAsync(new CreateRiskIndicatorRequest
        {
            IndicatorType = "synthetic-observation",
            Description = "Synthetic retrieval detail test.",
            ObservedAt = new DateTimeOffset(
                2026, 4, 5, 10, 30, 0, TimeSpan.Zero),
            SourceSystemId = sourceSystem.Id
        });
        var linkedAlert = await CreateAlertAsync(new CreateAlertRequest
        {
            AlertReference = "SYN-DETAIL-001",
            Description = "Synthetic linked alert retrieval test.",
            CreatedAt = new DateTimeOffset(
                2026, 4, 5, 10, 35, 0, TimeSpan.Zero),
            Status = "open",
            RiskIndicatorId = riskIndicator.Id
        });
        var unlinkedAlert = await CreateAlertAsync(new CreateAlertRequest
        {
            AlertReference = "SYN-DETAIL-002",
            Description = "Synthetic unlinked alert retrieval test.",
            CreatedAt = new DateTimeOffset(
                2026, 4, 5, 10, 40, 0, TimeSpan.Zero),
            Status = "pending"
        });

        var storedSource = await GetSuccessResponseAsync<SourceSystemResponse>(
            $"/api/v1/source-systems/{sourceSystem.Id}");
        var storedIndicator = await GetSuccessResponseAsync<RiskIndicatorResponse>(
            $"/api/v1/risk-indicators/{riskIndicator.Id}");
        var storedLinkedAlert = await GetSuccessResponseAsync<AlertResponse>(
            $"/api/v1/alerts/{linkedAlert.Id}");
        var storedUnlinkedAlert = await GetSuccessResponseAsync<AlertResponse>(
            $"/api/v1/alerts/{unlinkedAlert.Id}");

        Assert.Equal(sourceSystem, storedSource);
        Assert.Equal(riskIndicator, storedIndicator);
        Assert.Equal(linkedAlert, storedLinkedAlert);
        Assert.Equal(unlinkedAlert, storedUnlinkedAlert);
        Assert.Equal(sourceSystem.Id, storedIndicator.SourceSystemId);
        Assert.Equal(riskIndicator.Id, storedLinkedAlert.RiskIndicatorId);
        Assert.Null(storedUnlinkedAlert.RiskIndicatorId);

        await AssertGetStatusAsync(
            $"/api/v1/source-systems/{Guid.NewGuid()}",
            HttpStatusCode.NotFound);
        await AssertGetStatusAsync(
            $"/api/v1/risk-indicators/{Guid.NewGuid()}",
            HttpStatusCode.NotFound);
        await AssertGetStatusAsync(
            $"/api/v1/alerts/{Guid.NewGuid()}",
            HttpStatusCode.NotFound);
        await AssertGetStatusAsync(
            "/api/v1/source-systems/not-a-uuid",
            HttpStatusCode.BadRequest);
        await AssertGetStatusAsync(
            "/api/v1/risk-indicators/not-a-uuid",
            HttpStatusCode.BadRequest);
        await AssertGetStatusAsync(
            "/api/v1/alerts/not-a-uuid",
            HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Source_system_filtering_pagination_and_ordering_are_deterministic()
    {
        var name = $"RetrievalSource{Guid.NewGuid():N}";
        var created = new List<SourceSystemResponse>();
        for (var index = 0; index < 3; index++)
        {
            created.Add(await CreateSourceSystemAsync(new CreateSourceSystemRequest
            {
                SourceName = name,
                SourceDescription = $"Synthetic retrieval record {index}."
            }));
        }

        await CreateSourceSystemAsync(new CreateSourceSystemRequest
        {
            SourceName = $"Unrelated{Guid.NewGuid():N}",
            SourceDescription = "Synthetic unrelated retrieval record."
        });

        var expectedIds = created
            .Select(item => item.Id)
            .OrderBy(id => id.ToString("D"), StringComparer.Ordinal)
            .ToArray();
        var filtered = await GetPageAsync<SourceSystemResponse>(
            $"/api/v1/source-systems?sourceName={Uri.EscapeDataString(name.ToUpperInvariant())}&limit=2&offset=1");

        Assert.Equal(3, filtered.TotalCount);
        Assert.Equal(2, filtered.Limit);
        Assert.Equal(1, filtered.Offset);
        Assert.Equal(expectedIds.Skip(1).Take(2), filtered.Items.Select(item => item.Id));

        var defaults = await GetPageAsync<SourceSystemResponse>(
            $"/api/v1/source-systems?sourceName={Uri.EscapeDataString(name)}");
        Assert.Equal(20, defaults.Limit);
        Assert.Equal(0, defaults.Offset);
        Assert.Equal(3, defaults.TotalCount);
        Assert.Equal(3, defaults.Items.Count);

        var maximumLimit = await GetPageAsync<SourceSystemResponse>(
            $"/api/v1/source-systems?sourceName={Uri.EscapeDataString(name)}&limit=100");
        Assert.Equal(100, maximumLimit.Limit);
        Assert.Equal(3, maximumLimit.TotalCount);

        var singleItem = await GetPageAsync<SourceSystemResponse>(
            $"/api/v1/source-systems?sourceName={Uri.EscapeDataString(name)}&limit=1");
        Assert.Single(singleItem.Items);

        var beyondResults = await GetPageAsync<SourceSystemResponse>(
            $"/api/v1/source-systems?sourceName={Uri.EscapeDataString(name)}&limit=2&offset=3");
        Assert.Empty(beyondResults.Items);
        Assert.Equal(3, beyondResults.TotalCount);

        var empty = await GetPageAsync<SourceSystemResponse>(
            $"/api/v1/source-systems?sourceName=missing-{Guid.NewGuid():N}");
        Assert.Empty(empty.Items);
        Assert.Equal(0, empty.TotalCount);
    }

    [Fact]
    public async Task Risk_indicator_filters_are_combined_and_results_are_ordered()
    {
        var sourceSystem = await CreateSourceSystemAsync();
        var otherSourceSystem = await CreateSourceSystemAsync();
        var typeToken = $"RiskType{Guid.NewGuid():N}";
        var baseTime = new DateTimeOffset(2026, 2, 1, 0, 0, 0, TimeSpan.Zero);
        var matching = new List<RiskIndicatorResponse>();

        foreach (var observedAt in new[] { baseTime, baseTime, baseTime.AddDays(1) })
        {
            matching.Add(await CreateRiskIndicatorAsync(new CreateRiskIndicatorRequest
            {
                IndicatorType = typeToken,
                Description = "Synthetic matching retrieval record.",
                ObservedAt = observedAt,
                SourceSystemId = sourceSystem.Id
            }));
        }

        await CreateRiskIndicatorAsync(new CreateRiskIndicatorRequest
        {
            IndicatorType = $"OtherType{Guid.NewGuid():N}",
            Description = "Synthetic indicator excluded by type filter.",
            ObservedAt = baseTime.AddDays(2),
            SourceSystemId = sourceSystem.Id
        });
        await CreateRiskIndicatorAsync(new CreateRiskIndicatorRequest
        {
            IndicatorType = typeToken,
            Description = "Synthetic indicator excluded by source filter.",
            ObservedAt = baseTime.AddDays(3),
            SourceSystemId = otherSourceSystem.Id
        });

        var expectedIds = matching
            .OrderByDescending(item => item.ObservedAt)
            .ThenBy(item => item.Id.ToString("D"), StringComparer.Ordinal)
            .Select(item => item.Id)
            .ToArray();
        var query =
            $"/api/v1/risk-indicators?sourceSystemId={sourceSystem.Id}&indicatorType={Uri.EscapeDataString(typeToken.ToUpperInvariant())}";
        var page = await GetPageAsync<RiskIndicatorResponse>($"{query}&limit=2&offset=1");

        Assert.Equal(3, page.TotalCount);
        Assert.Equal(2, page.Limit);
        Assert.Equal(1, page.Offset);
        Assert.Equal(expectedIds.Skip(1).Take(2), page.Items.Select(item => item.Id));
        Assert.All(page.Items, item => Assert.Equal(sourceSystem.Id, item.SourceSystemId));

        var defaults = await GetPageAsync<RiskIndicatorResponse>(query);
        Assert.Equal(20, defaults.Limit);
        Assert.Equal(0, defaults.Offset);
        Assert.Equal(3, defaults.TotalCount);

        var maximumLimit = await GetPageAsync<RiskIndicatorResponse>($"{query}&limit=100");
        Assert.Equal(100, maximumLimit.Limit);
        Assert.Equal(3, maximumLimit.TotalCount);

        var empty = await GetPageAsync<RiskIndicatorResponse>(
            $"/api/v1/risk-indicators?sourceSystemId={sourceSystem.Id}&indicatorType=missing-{Guid.NewGuid():N}");
        Assert.Empty(empty.Items);
        Assert.Equal(0, empty.TotalCount);
    }

    [Fact]
    public async Task Alert_filters_are_combined_and_results_are_ordered()
    {
        var sourceSystem = await CreateSourceSystemAsync();
        var matchingIndicator = await CreateRiskIndicatorAsync(sourceSystem.Id);
        var otherIndicator = await CreateRiskIndicatorAsync(sourceSystem.Id);
        var statusToken = $"ReviewStatus{Guid.NewGuid():N}";
        var baseTime = new DateTimeOffset(2026, 3, 1, 0, 0, 0, TimeSpan.Zero);
        var matching = new List<AlertResponse>();

        foreach (var createdAt in new[] { baseTime, baseTime, baseTime.AddDays(1) })
        {
            matching.Add(await CreateAlertAsync(new CreateAlertRequest
            {
                AlertReference = $"SYN-{Guid.NewGuid():N}",
                Description = "Synthetic matching retrieval alert.",
                CreatedAt = createdAt,
                Status = statusToken,
                RiskIndicatorId = matchingIndicator.Id
            }));
        }

        await CreateAlertAsync(new CreateAlertRequest
        {
            AlertReference = $"SYN-{Guid.NewGuid():N}",
            Description = "Synthetic alert excluded by indicator filter.",
            CreatedAt = baseTime.AddDays(2),
            Status = statusToken,
            RiskIndicatorId = otherIndicator.Id
        });
        await CreateAlertAsync(new CreateAlertRequest
        {
            AlertReference = $"SYN-{Guid.NewGuid():N}",
            Description = "Synthetic alert excluded by status filter.",
            CreatedAt = baseTime.AddDays(3),
            Status = "different-status",
            RiskIndicatorId = matchingIndicator.Id
        });

        var expectedIds = matching
            .OrderByDescending(item => item.CreatedAt)
            .ThenBy(item => item.Id.ToString("D"), StringComparer.Ordinal)
            .Select(item => item.Id)
            .ToArray();
        var query =
            $"/api/v1/alerts?status={Uri.EscapeDataString(statusToken.ToUpperInvariant())}&riskIndicatorId={matchingIndicator.Id}";
        var page = await GetPageAsync<AlertResponse>($"{query}&limit=2&offset=1");

        Assert.Equal(3, page.TotalCount);
        Assert.Equal(2, page.Limit);
        Assert.Equal(1, page.Offset);
        Assert.Equal(expectedIds.Skip(1).Take(2), page.Items.Select(item => item.Id));
        Assert.All(page.Items, item =>
            Assert.Equal(matchingIndicator.Id, item.RiskIndicatorId));

        var defaults = await GetPageAsync<AlertResponse>(query);
        Assert.Equal(20, defaults.Limit);
        Assert.Equal(0, defaults.Offset);
        Assert.Equal(3, defaults.TotalCount);

        var maximumLimit = await GetPageAsync<AlertResponse>($"{query}&limit=100");
        Assert.Equal(100, maximumLimit.Limit);
        Assert.Equal(3, maximumLimit.TotalCount);

        var empty = await GetPageAsync<AlertResponse>(
            $"/api/v1/alerts?status=missing-{Guid.NewGuid():N}");
        Assert.Empty(empty.Items);
        Assert.Equal(0, empty.TotalCount);
    }

    [Fact]
    public async Task Retrieval_rejects_invalid_filters_and_pagination()
    {
        var invalidRequests = new[]
        {
            "/api/v1/source-systems?sourceName=",
            "/api/v1/source-systems?sourceName=%20",
            "/api/v1/risk-indicators?sourceSystemId=not-a-uuid",
            "/api/v1/risk-indicators?indicatorType=%20",
            "/api/v1/alerts?riskIndicatorId=not-a-uuid",
            "/api/v1/alerts?status=%20",
            "/api/v1/source-systems?limit=not-an-integer",
            "/api/v1/source-systems?limit=0",
            "/api/v1/risk-indicators?limit=101",
            "/api/v1/alerts?limit=-1",
            "/api/v1/source-systems?offset=-1",
            "/api/v1/risk-indicators?offset=not-an-integer",
            "/api/v1/alerts?offset=2147483648"
        };

        foreach (var requestUri in invalidRequests)
        {
            await AssertGetStatusAsync(requestUri, HttpStatusCode.BadRequest);
        }
    }

    [Fact]
    public async Task Review_interface_renders_all_seven_pages_and_relationship_links()
    {
        var sourceSystem = await CreateSourceSystemAsync(new CreateSourceSystemRequest
        {
            SourceName = $"Review UI Source {Guid.NewGuid():N}",
            SourceDescription = "Synthetic source used by the review interface test."
        });
        var riskIndicator = await CreateRiskIndicatorAsync(new CreateRiskIndicatorRequest
        {
            IndicatorType = "ui-observation",
            Description = "Synthetic risk indicator displayed by the review interface.",
            ObservedAt = new DateTimeOffset(2026, 5, 10, 9, 30, 0, TimeSpan.Zero),
            SourceSystemId = sourceSystem.Id
        });
        var alert = await CreateAlertAsync(new CreateAlertRequest
        {
            AlertReference = "SYN-UI-001",
            Description = "Synthetic alert displayed by the review interface.",
            CreatedAt = new DateTimeOffset(2026, 5, 10, 10, 0, 0, TimeSpan.Zero),
            Status = "open",
            RiskIndicatorId = riskIndicator.Id
        });

        var home = await GetPageHtmlAsync("/");
        Assert.Contains("Review trusted information", home);
        Assert.Contains("/SourceSystems", home);
        Assert.Contains("/RiskIndicators", home);
        Assert.Contains("/Alerts", home);

        var sourceList = await GetPageHtmlAsync(
            $"/SourceSystems?sourceName={Uri.EscapeDataString(sourceSystem.SourceName)}");
        Assert.Contains(sourceSystem.SourceName, sourceList);
        Assert.Contains(sourceSystem.SourceDescription, sourceList);
        Assert.Contains($"/SourceSystems/Details/{sourceSystem.Id}", sourceList);

        var sourceDetails = await GetPageHtmlAsync($"/SourceSystems/Details/{sourceSystem.Id}");
        Assert.Contains(sourceSystem.SourceName, sourceDetails);
        Assert.Contains(sourceSystem.SourceDescription, sourceDetails);

        var indicatorList = await GetPageHtmlAsync(
            $"/RiskIndicators?sourceSystemId={sourceSystem.Id}&indicatorType=ui-observation");
        Assert.Contains(riskIndicator.Description, indicatorList);
        Assert.Contains($"/RiskIndicators/Details/{riskIndicator.Id}", indicatorList);
        Assert.Contains($"/SourceSystems/Details/{sourceSystem.Id}", indicatorList);

        var indicatorDetails = await GetPageHtmlAsync(
            $"/RiskIndicators/Details/{riskIndicator.Id}");
        Assert.Contains(riskIndicator.Description, indicatorDetails);
        Assert.Contains($"/SourceSystems/Details/{sourceSystem.Id}", indicatorDetails);

        var alertList = await GetPageHtmlAsync(
            $"/Alerts?status=op&riskIndicatorId={riskIndicator.Id}");
        Assert.Contains(alert.Description, alertList);
        Assert.Contains($"/Alerts/Details/{alert.Id}", alertList);
        Assert.Contains($"/RiskIndicators/Details/{riskIndicator.Id}", alertList);

        var alertDetails = await GetPageHtmlAsync($"/Alerts/Details/{alert.Id}");
        Assert.Contains(alert.Description, alertDetails);
        Assert.Contains(alert.AlertReference, alertDetails);
        Assert.Contains($"/RiskIndicators/Details/{riskIndicator.Id}", alertDetails);
    }

    [Fact]
    public async Task Review_interface_preserves_filters_on_pagination_and_handles_empty_invalid_and_missing()
    {
        var sourceName = $"Paged Review Source {Guid.NewGuid():N}";
        await CreateSourceSystemAsync(new CreateSourceSystemRequest
        {
            SourceName = sourceName,
            SourceDescription = "Synthetic pagination fixture one."
        });
        await CreateSourceSystemAsync(new CreateSourceSystemRequest
        {
            SourceName = sourceName,
            SourceDescription = "Synthetic pagination fixture two."
        });

        var pagedResponse = await _client.GetAsync(
            $"/SourceSystems?sourceName={Uri.EscapeDataString(sourceName)}&limit=1");
        Assert.Equal(HttpStatusCode.OK, pagedResponse.StatusCode);
        var pagedHtml = await pagedResponse.Content.ReadAsStringAsync();
        Assert.Contains("2 matching source systems", pagedHtml);
        Assert.Contains("sourceName=", pagedHtml);
        Assert.Contains("offset=1", pagedHtml);

        var emptyHtml = await GetPageHtmlAsync(
            $"/Alerts?status=no-match-{Guid.NewGuid():N}");
        Assert.Contains("No alerts found", emptyHtml);

        using var invalidFilter = await _client.GetAsync("/SourceSystems?sourceName=%20");
        Assert.Equal(HttpStatusCode.BadRequest, invalidFilter.StatusCode);
        Assert.Contains(
            "Source name filter cannot be empty",
            await invalidFilter.Content.ReadAsStringAsync());

        using var invalidPage = await _client.GetAsync("/RiskIndicators?limit=101");
        Assert.Equal(HttpStatusCode.BadRequest, invalidPage.StatusCode);
        Assert.Contains(
            "Limit must be between 1 and 100",
            await invalidPage.Content.ReadAsStringAsync());

        using var invalidId = await _client.GetAsync("/Alerts/Details/not-a-uuid");
        Assert.Equal(HttpStatusCode.BadRequest, invalidId.StatusCode);
        Assert.Contains(
            "identifier is not a valid UUID",
            await invalidId.Content.ReadAsStringAsync());

        using var missingId = await _client.GetAsync(
            $"/RiskIndicators/Details/{Guid.NewGuid()}");
        Assert.Equal(HttpStatusCode.NotFound, missingId.StatusCode);
        Assert.Contains(
            "requested risk indicator was not found",
            await missingId.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Review_interface_displays_a_safe_message_for_database_errors()
    {
        await ExecuteSqlAsync(
            "ALTER TABLE sentinel.source_system RENAME TO source_system_review_test_unavailable;");

        try
        {
            using var response = await _client.GetAsync("/SourceSystems");
            Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
            Assert.Contains(
                "Source systems could not be loaded",
                await response.Content.ReadAsStringAsync());
        }
        finally
        {
            await ExecuteSqlAsync(
                "ALTER TABLE sentinel.source_system_review_test_unavailable RENAME TO source_system;");
        }
    }

    [Fact]
    public async Task Api_and_review_page_reads_do_not_change_persisted_records()
    {
        var sourceSystem = await CreateSourceSystemAsync(new CreateSourceSystemRequest
        {
            SourceName = $"Read-only verification {Guid.NewGuid():N}",
            SourceDescription = "Synthetic record for read-only verification."
        });
        var riskIndicator = await CreateRiskIndicatorAsync(new CreateRiskIndicatorRequest
        {
            IndicatorType = "read-only-verification",
            Description = "Synthetic indicator for read-only verification.",
            ObservedAt = new DateTimeOffset(2026, 6, 1, 10, 0, 0, TimeSpan.Zero),
            SourceSystemId = sourceSystem.Id
        });
        var alert = await CreateAlertAsync(new CreateAlertRequest
        {
            AlertReference = $"SYN-READ-{Guid.NewGuid():N}",
            Description = "Synthetic alert for read-only verification.",
            CreatedAt = new DateTimeOffset(2026, 6, 1, 10, 5, 0, TimeSpan.Zero),
            Status = "read-only-verification",
            RiskIndicatorId = riskIndicator.Id
        });

        var before = new[]
        {
            await TableSnapshotAsync("source_system"),
            await TableSnapshotAsync("risk_indicator"),
            await TableSnapshotAsync("alert")
        };

        var readRequests = new[]
        {
            $"/api/v1/source-systems?sourceName={Uri.EscapeDataString(sourceSystem.SourceName)}",
            $"/api/v1/source-systems/{sourceSystem.Id}",
            $"/api/v1/risk-indicators?sourceSystemId={sourceSystem.Id}",
            $"/api/v1/risk-indicators/{riskIndicator.Id}",
            $"/api/v1/alerts?riskIndicatorId={riskIndicator.Id}",
            $"/api/v1/alerts/{alert.Id}",
            "/",
            $"/SourceSystems?sourceName={Uri.EscapeDataString(sourceSystem.SourceName)}",
            $"/SourceSystems/Details/{sourceSystem.Id}",
            $"/RiskIndicators?sourceSystemId={sourceSystem.Id}",
            $"/RiskIndicators/Details/{riskIndicator.Id}",
            $"/Alerts?riskIndicatorId={riskIndicator.Id}",
            $"/Alerts/Details/{alert.Id}"
        };

        foreach (var requestUri in readRequests)
        {
            using var response = await _client.GetAsync(requestUri);
            Assert.Equal(
                HttpStatusCode.OK,
                response.StatusCode);
        }

        var after = new[]
        {
            await TableSnapshotAsync("source_system"),
            await TableSnapshotAsync("risk_indicator"),
            await TableSnapshotAsync("alert")
        };

        Assert.Equal(before, after);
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

    private async Task<PagedResponse<TItem>> GetPageAsync<TItem>(string requestUri)
    {
        using var response = await _client.GetAsync(requestUri);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await ReadResponseAsync<PagedResponse<TItem>>(response);
    }

    private async Task<TResponse> GetSuccessResponseAsync<TResponse>(string requestUri)
    {
        using var response = await _client.GetAsync(requestUri);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await ReadResponseAsync<TResponse>(response);
    }

    private async Task AssertGetStatusAsync(
        string requestUri,
        HttpStatusCode expectedStatus)
    {
        using var response = await _client.GetAsync(requestUri);
        Assert.Equal(expectedStatus, response.StatusCode);
    }

    private async Task<string> GetPageHtmlAsync(string requestUri)
    {
        using var response = await _client.GetAsync(requestUri);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadAsStringAsync();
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

    private async Task<string> TableSnapshotAsync(string tableName)
    {
        await using var connection = await _dataSource.OpenConnectionAsync();
        await using var command = new NpgsqlCommand(
            $"""
            SELECT COALESCE(
                jsonb_agg(to_jsonb(records) ORDER BY id)::text,
                '[]'
            )
            FROM sentinel.{tableName} AS records;
            """,
            connection);
        return (string)(await command.ExecuteScalarAsync()
            ?? throw new InvalidOperationException("The table snapshot query returned no result."));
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
