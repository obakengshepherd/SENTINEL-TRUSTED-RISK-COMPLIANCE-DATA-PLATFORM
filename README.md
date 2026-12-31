# Sentinel

Sentinel currently provides an ASP.NET Core Razor Pages foundation targeting .NET 10, Npgsql PostgreSQL connectivity, and liveness/readiness health checks. Database initialization uses [FluentMigrator](https://github.com/fluentmigrator/fluentmigrator), an established .NET migration runner. The current ingestion foundation includes three PostgreSQL tables—`source_system`, `risk_indicator`, and `alert`—and the `POST /api/v1/source-systems`, `POST /api/v1/risk-indicators`, and `POST /api/v1/alerts` endpoints. Read-only list and detail `GET` endpoints are also available for all three resources, with optional filters and pagination. Investigation, Evidence, and Review Outcome are planned but not yet implemented.

## Local development

Requirements: .NET 10 SDK and Docker Desktop with Docker Compose.

In PowerShell, set a local-only password and start the PostgreSQL service:

```powershell
$securePassword = Read-Host "Local PostgreSQL password" -AsSecureString
$env:POSTGRES_PASSWORD = [System.Net.NetworkCredential]::new("", $securePassword).Password
$env:SENTINEL_DB_PORT = "55432"
docker compose config --quiet
docker compose up -d db
$env:ConnectionStrings__SentinelDb = "Host=localhost;Port=$env:SENTINEL_DB_PORT;Database=sentinel;Username=sentinel;Password=$env:POSTGRES_PASSWORD"
dotnet run --no-launch-profile --urls http://localhost:5080
```

At startup the application applies pending migrations. Repeated starts skip migrations already recorded by FluentMigrator. A migration failure is logged and prevents application startup.

Check application liveness and PostgreSQL connectivity:

```powershell
curl.exe -i http://localhost:5080/health/live
curl.exe -i http://localhost:5080/health/ready
```

Build and run the database-backed test suite against a separate local test database:

```powershell
$env:POSTGRES_DB = "sentinel_test"
$env:SENTINEL_DB_PORT = "55435"
docker compose -p sentinel-test up -d db
dotnet build Sentinel.csproj
$env:SENTINEL_TEST_CONNECTION_STRING = "Host=localhost;Port=$env:SENTINEL_DB_PORT;Database=$env:POSTGRES_DB;Username=sentinel;Password=$env:POSTGRES_PASSWORD"
dotnet test tests\Sentinel.Tests\Sentinel.Tests.csproj
docker compose -p sentinel-test down -v
```

The app reads its connection string from `ConnectionStrings__SentinelDb`; credentials are not stored in the repository. Stop the local PostgreSQL service with `docker compose down`.
