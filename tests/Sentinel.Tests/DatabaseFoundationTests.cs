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
        Assert.Equal(2, appliedMigrationCount);
        Assert.Equal(3, businessTableCount);
    }

    [Fact]
    public async Task Rerunning_migrations_does_not_duplicate_schema_or_tracking()
    {
        RunMigrations();

        Assert.True(await SchemaExistsAsync("sentinel"));
        Assert.Equal(2, await AppliedMigrationCountAsync());
        Assert.Equal(3, await TableCountAsync("sentinel"));
    }

    [Fact]
    public async Task Migration_failure_is_reported_and_can_be_retried_after_repair()
    {
        await ExecuteSqlAsync(
            "DELETE FROM public.\"VersionInfo\" WHERE \"Version\" IN (1, 2);");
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
        Assert.Equal(2, await AppliedMigrationCountAsync());
        Assert.Equal(3, await TableCountAsync("sentinel"));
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
