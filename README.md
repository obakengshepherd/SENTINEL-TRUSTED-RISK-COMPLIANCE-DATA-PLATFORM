# Sentinel

Sentinel is a decision-support platform for bringing risk and compliance information together and making it more useful for human review. It does not make automated decisions.

The .NET 10 application uses Razor Pages, Npgsql, PostgreSQL, and FluentMigrator. Its six database tables cover Source System, Risk Indicator, Alert, Investigation, Evidence, and Review Outcome. Existing ingestion and retrieval APIs and review pages support source systems, risk indicators, and alerts. Investigations can be created and retrieved; evidence can be recorded and retrieved for an investigation; and review outcomes can be recorded and retrieved. The review interface includes investigation list and detail pages, investigation creation, and forms for recording evidence and outcomes. These workflows are create-and-view only; editing and deletion are not available.

## Local development

Requirements are: .NET 10 SDK and Docker Desktop with Docker Compose.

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
