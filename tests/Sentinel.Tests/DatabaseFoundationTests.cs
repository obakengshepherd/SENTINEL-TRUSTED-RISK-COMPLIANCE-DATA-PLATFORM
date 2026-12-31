using System.Net;
using FluentMigrator.Runner;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Sentinel.Tests;

[CollectionDefinition("PostgreSQL integration", DisableParallelization = true)]
public sealed class PostgreSqlIntegrationCollection
{
}

[Collection("PostgreSQL integration")]
public sealed class DatabaseFoundationTests : IDisposable
{
    private readonly string? _originalConnectionString;
    private readonly string _testConnectionString;
    private readonly NpgsqlDataSource _dataSource;
    private readonly WebApplicationFactory<Program> _factory;
    private readonly HttpClient _client;

    public DatabaseFoundationTests()
    {
        var testConnectionString =
            Environment.GetEnvironmentVariable("SENTINEL_TEST_CONNECTION_STRING");
        if (string.IsNullOrWhiteSpace(testConnectionString))
        {
            throw new InvalidOperationException(
                "Set SENTINEL_TEST_CONNECTION_STRING to a separate local PostgreSQL test database.");
        }

        _testConnectionString = testConnectionString;
        _originalConnectionString =
            Environment.GetEnvironmentVariable("ConnectionStrings__SentinelDb");
        Environment.SetEnvironmentVariable(
            "ConnectionStrings__SentinelDb",
            _testConnectionString);

        _dataSource = NpgsqlDataSource.Create(_testConnectionString);
        _factory = new WebApplicationFactory<Program>();
        _client = _factory.CreateClient();
    }

    [Fact]
    public async Task Application_startup_applies_the_migrations_to_a_fresh_database()
    {
        var response = await _client.GetAsync("/");
        var schemaExists = await SchemaExistsAsync("sentinel");
        var appliedMigrationCount = await AppliedMigrationCountAsync();
        var businessTableCount = await TableCountAsync("sentinel");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(schemaExists);
        Assert.Equal(3, appliedMigrationCount);
        Assert.Equal(6, businessTableCount);
    }

    [Fact]
    public async Task Ingestion_tables_match_the_approved_database_model()
    {
        var expectedColumns =
            new Dictionary<string, Dictionary<string, (string DataType, bool IsNullable)>>
            {
                ["source_system"] = new()
                {
                    ["id"] = ("uuid", false),
                    ["source_name"] = ("text", false),
                    ["source_description"] = ("text", false)
                },
                ["risk_indicator"] = new()
                {
                    ["id"] = ("uuid", false),
                    ["indicator_type"] = ("character varying", false),
                    ["description"] = ("text", false),
                    ["observed_at"] = ("timestamp with time zone", false),
                    ["source_system_id"] = ("uuid", false)
                },
                ["alert"] = new()
                {
                    ["id"] = ("uuid", false),
                    ["alert_reference"] = ("text", false),
                    ["description"] = ("text", false),
                    ["created_at"] = ("timestamp with time zone", false),
                    ["status"] = ("character varying", false),
                    ["risk_indicator_id"] = ("uuid", true)
                },
                ["investigation"] = new()
                {
                    ["id"] = ("uuid", false),
                    ["reference"] = ("text", false),
                    ["assigned_reviewer"] = ("text", false),
                    ["status"] = ("character varying", false),
                    ["opened_at"] = ("timestamp with time zone", false),
                    ["alert_id"] = ("uuid", true)
                },
                ["evidence"] = new()
                {
                    ["id"] = ("uuid", false),
                    ["evidence_type"] = ("character varying", false),
                    ["description"] = ("text", false),
                    ["source_reference"] = ("text", false),
                    ["recorded_at"] = ("timestamp with time zone", false),
                    ["investigation_id"] = ("uuid", false)
                },
                ["review_outcome"] = new()
                {
                    ["id"] = ("uuid", false),
                    ["outcome_type"] = ("character varying", false),
                    ["rationale"] = ("text", false),
                    ["reviewer"] = ("text", false),
                    ["decided_at"] = ("timestamp with time zone", false),
                    ["investigation_id"] = ("uuid", false)
                }
            };

        foreach (var (tableName, expectedTableColumns) in expectedColumns)
        {
            var actualColumns = await ColumnsAsync(tableName);
            Assert.Equal(expectedTableColumns.Count, actualColumns.Count);
            foreach (var (columnName, expectedColumn) in expectedTableColumns)
            {
                Assert.True(
                    actualColumns.TryGetValue(columnName, out var actualColumn),
                    $"Missing column sentinel.{tableName}.{columnName}.");
                Assert.Equal(expectedColumn.DataType, actualColumn.DataType);
                Assert.Equal(expectedColumn.IsNullable, actualColumn.IsNullable);
            }

            Assert.Equal(
                ["id"],
                await PrimaryKeyColumnsAsync(tableName));
        }

        Assert.Equal(
            [
                "alert.risk_indicator_id->risk_indicator.id",
                "evidence.investigation_id->investigation.id",
                "investigation.alert_id->alert.id",
                "review_outcome.investigation_id->investigation.id",
                "risk_indicator.source_system_id->source_system.id"
            ],
            await ForeignKeyDefinitionsAsync());

        var checkConstraints = await CheckConstraintsAsync();
        Assert.Equal(5, checkConstraints.Count);
        Assert.Contains(
            checkConstraints,
            check => check.TableName == "risk_indicator"
                && check.Definition.Contains("indicator_type", StringComparison.OrdinalIgnoreCase)
                && check.Definition.Contains("btrim", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(
            checkConstraints,
            check => check.TableName == "alert"
                && check.Definition.Contains("status", StringComparison.OrdinalIgnoreCase)
                && check.Definition.Contains("btrim", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(
            checkConstraints,
            check => check.TableName == "investigation"
                && check.Definition.Contains("status", StringComparison.OrdinalIgnoreCase)
                && check.Definition.Contains("btrim", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(
            checkConstraints,
            check => check.TableName == "evidence"
                && check.Definition.Contains("evidence_type", StringComparison.OrdinalIgnoreCase)
                && check.Definition.Contains("btrim", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(
            checkConstraints,
            check => check.TableName == "review_outcome"
                && check.Definition.Contains("outcome_type", StringComparison.OrdinalIgnoreCase)
                && check.Definition.Contains("btrim", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Rerunning_migrations_does_not_duplicate_schema_or_tracking()
    {
        RunMigrations();

        Assert.True(await SchemaExistsAsync("sentinel"));
        Assert.Equal(3, await AppliedMigrationCountAsync());
        Assert.Equal(6, await TableCountAsync("sentinel"));
    }

    [Fact]
    public async Task Migration_failure_is_reported_and_can_be_retried_after_repair()
    {
        await ExecuteSqlAsync(
            "DELETE FROM public.\"VersionInfo\" WHERE \"Version\" IN (1, 2, 3);");
        Exception? migrationFailure;

        try
        {
            migrationFailure = Record.Exception(RunMigrations);
        }
        finally
        {
            await ExecuteSqlAsync("DROP SCHEMA IF EXISTS sentinel CASCADE;");
            RunMigrations();
        }

        Assert.NotNull(migrationFailure);
        Assert.Contains("sentinel", migrationFailure.ToString(), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(3, await AppliedMigrationCountAsync());
        Assert.Equal(6, await TableCountAsync("sentinel"));
    }

    [Fact]
    public async Task Health_endpoints_confirm_liveness_and_postgresql_connectivity()
    {
        var liveness = await _client.GetAsync("/health/live");
        var readiness = await _client.GetAsync("/health/ready");

        Assert.Equal(HttpStatusCode.OK, liveness.StatusCode);
        Assert.Equal(HttpStatusCode.OK, readiness.StatusCode);
        Assert.Contains("Healthy", await readiness.Content.ReadAsStringAsync());
    }

    [Fact]
    public void Startup_reports_database_migration_connection_failures()
    {
        var previousConnectionString =
            Environment.GetEnvironmentVariable("ConnectionStrings__SentinelDb");
        Environment.SetEnvironmentVariable(
            "ConnectionStrings__SentinelDb",
            "Host=127.0.0.1;Port=1;Database=sentinel;Username=sentinel;Password=test;Timeout=1");

        try
        {
            using var failingFactory = new WebApplicationFactory<Program>();
            var exception = Record.Exception(() => failingFactory.CreateClient());

            Assert.NotNull(exception);
            Assert.Contains("127.0.0.1", exception.ToString(), StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            Environment.SetEnvironmentVariable(
                "ConnectionStrings__SentinelDb",
                previousConnectionString);
        }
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

    private async Task<bool> SchemaExistsAsync(string schemaName)
    {
        await using var connection = await _dataSource.OpenConnectionAsync();
        await using var command = new NpgsqlCommand(
            "SELECT EXISTS (SELECT 1 FROM information_schema.schemata WHERE schema_name = @name);",
            connection);
        command.Parameters.AddWithValue("name", schemaName);
        return (bool)(await command.ExecuteScalarAsync()
            ?? throw new InvalidOperationException("The schema existence query returned no result."));
    }

    private async Task<int> AppliedMigrationCountAsync()
    {
        await using var connection = await _dataSource.OpenConnectionAsync();
        await using var command = new NpgsqlCommand(
            "SELECT COUNT(*) FROM public.\"VersionInfo\";",
            connection);
        return Convert.ToInt32(await command.ExecuteScalarAsync());
    }

    private async Task<int> TableCountAsync(string schemaName)
    {
        await using var connection = await _dataSource.OpenConnectionAsync();
        await using var command = new NpgsqlCommand(
            "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = @name;",
            connection);
        command.Parameters.AddWithValue("name", schemaName);
        return Convert.ToInt32(await command.ExecuteScalarAsync());
    }

    private async Task<Dictionary<string, (string DataType, bool IsNullable)>> ColumnsAsync(
        string tableName)
    {
        await using var connection = await _dataSource.OpenConnectionAsync();
        await using var command = new NpgsqlCommand(
            """
            SELECT column_name, data_type, is_nullable
            FROM information_schema.columns
            WHERE table_schema = 'sentinel' AND table_name = @table_name
            ORDER BY ordinal_position;
            """,
            connection);
        command.Parameters.AddWithValue("table_name", tableName);

        var columns = new Dictionary<string, (string DataType, bool IsNullable)>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            columns.Add(
                reader.GetString(0),
                (reader.GetString(1), reader.GetString(2) == "YES"));
        }

        return columns;
    }

    private async Task<string[]> PrimaryKeyColumnsAsync(string tableName)
    {
        await using var connection = await _dataSource.OpenConnectionAsync();
        await using var command = new NpgsqlCommand(
            """
            SELECT key_column.column_name
            FROM information_schema.table_constraints AS table_constraint
            JOIN information_schema.key_column_usage AS key_column
              ON key_column.constraint_catalog = table_constraint.constraint_catalog
             AND key_column.constraint_schema = table_constraint.constraint_schema
             AND key_column.constraint_name = table_constraint.constraint_name
             AND key_column.table_name = table_constraint.table_name
            WHERE table_constraint.constraint_schema = 'sentinel'
              AND table_constraint.table_name = @table_name
              AND table_constraint.constraint_type = 'PRIMARY KEY'
            ORDER BY key_column.ordinal_position;
            """,
            connection);
        command.Parameters.AddWithValue("table_name", tableName);

        var columns = new List<string>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            columns.Add(reader.GetString(0));
        }

        return columns.ToArray();
    }

    private async Task<string[]> ForeignKeyDefinitionsAsync()
    {
        await using var connection = await _dataSource.OpenConnectionAsync();
        await using var command = new NpgsqlCommand(
            """
            SELECT source.table_name || '.' || source.column_name || '->'
                   || target.table_name || '.' || target.column_name
            FROM information_schema.table_constraints AS table_constraint
            JOIN information_schema.key_column_usage AS source
              ON source.constraint_catalog = table_constraint.constraint_catalog
             AND source.constraint_schema = table_constraint.constraint_schema
             AND source.constraint_name = table_constraint.constraint_name
             AND source.table_name = table_constraint.table_name
            JOIN information_schema.constraint_column_usage AS target
              ON target.constraint_catalog = table_constraint.constraint_catalog
             AND target.constraint_schema = table_constraint.constraint_schema
             AND target.constraint_name = table_constraint.constraint_name
            WHERE table_constraint.constraint_schema = 'sentinel'
              AND table_constraint.constraint_type = 'FOREIGN KEY'
            ORDER BY source.table_name, source.column_name;
            """,
            connection);

        var definitions = new List<string>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            definitions.Add(reader.GetString(0));
        }

        return definitions.ToArray();
    }

    private async Task<List<(string TableName, string Definition)>> CheckConstraintsAsync()
    {
        await using var connection = await _dataSource.OpenConnectionAsync();
        await using var command = new NpgsqlCommand(
            """
            SELECT table_relation.relname, pg_get_constraintdef(constraint_row.oid)
            FROM pg_constraint AS constraint_row
            JOIN pg_class AS table_relation
              ON table_relation.oid = constraint_row.conrelid
            JOIN pg_namespace AS table_schema
              ON table_schema.oid = table_relation.relnamespace
            WHERE table_schema.nspname = 'sentinel'
              AND constraint_row.contype = 'c'
            ORDER BY table_relation.relname;
            """,
            connection);

        var definitions = new List<(string TableName, string Definition)>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            definitions.Add((reader.GetString(0), reader.GetString(1)));
        }

        return definitions;
    }

    private void RunMigrations()
    {
        using var scope = _factory.Services.CreateScope();
        scope.ServiceProvider
            .GetRequiredService<IMigrationRunner>()
            .MigrateUp();
    }

    private async Task ExecuteSqlAsync(string sql)
    {
        await using var connection = await _dataSource.OpenConnectionAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}
