# Sentinel

Sentinel currently contains an ASP.NET Core Razor Pages application foundation targeting .NET 10. It provides PostgreSQL connectivity through Npgsql and separate liveness and database-readiness health endpoints. No business workflows or database schema are included.

## Local development

Requirements: .NET 10 SDK and Docker Desktop with Docker Compose.

In PowerShell, configure a local-only password and start the PostgreSQL service:

```powershell
$securePassword = Read-Host "Local PostgreSQL password" -AsSecureString
$env:POSTGRES_PASSWORD = [System.Net.NetworkCredential]::new("", $securePassword).Password
$env:SENTINEL_DB_PORT = "55432"
docker compose config --quiet
docker compose up -d db
$env:ConnectionStrings__SentinelDb = "Host=localhost;Port=$env:SENTINEL_DB_PORT;Database=sentinel;Username=sentinel;Password=$env:POSTGRES_PASSWORD"
dotnet run --no-launch-profile --urls http://localhost:5080
```

Check application liveness and PostgreSQL connectivity:

```powershell
curl.exe -i http://localhost:5080/health/live
curl.exe -i http://localhost:5080/health/ready
```

Build and run tests against the separate local PostgreSQL instance:

```powershell
dotnet build Sentinel.csproj
$env:SENTINEL_TEST_CONNECTION_STRING = "Host=localhost;Port=$env:SENTINEL_DB_PORT;Database=sentinel;Username=sentinel;Password=$env:POSTGRES_PASSWORD"
dotnet test tests\Sentinel.Tests\Sentinel.Tests.csproj
```

The app reads its connection string from `ConnectionStrings__SentinelDb`; no database password is stored in the repository. Stop the local database with `docker compose down`.
