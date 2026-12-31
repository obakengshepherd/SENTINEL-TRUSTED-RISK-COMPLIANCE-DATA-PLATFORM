using FluentMigrator.Runner;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Npgsql;
using Sentinel.Api;
using Sentinel.Health;
using Sentinel.Migrations;
using Sentinel.Services;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("SentinelDb");
if (string.IsNullOrWhiteSpace(connectionString))
{
    throw new InvalidOperationException(
        "Set the ConnectionStrings__SentinelDb environment variable.");
}

builder.Services.AddRazorPages();
builder.Services.AddProblemDetails();
builder.Services.AddSingleton(_ => NpgsqlDataSource.Create(connectionString));
builder.Services.AddScoped<IIngestionService, IngestionService>();
builder.Services
    .AddHealthChecks()
    .AddCheck<DatabaseHealthCheck>("postgresql", tags: ["ready"]);
builder.Services
    .AddFluentMigratorCore()
    .ConfigureRunner(runner => runner
        .AddPostgres()
        .WithGlobalConnectionString(connectionString)
        .ScanIn(typeof(InitialSentinelSchema).Assembly).For.Migrations())
    .AddLogging(logging => logging.AddFluentMigratorConsole());

var app = builder.Build();

app.Logger.LogInformation("Applying pending database migrations.");
using (var migrationScope = app.Services.CreateScope())
{
    migrationScope.ServiceProvider
        .GetRequiredService<IMigrationRunner>()
        .MigrateUp();
}
app.Logger.LogInformation("Database migrations are up to date.");

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseRouting();
app.UseAuthorization();
app.UseStatusCodePages();

app.MapStaticAssets();
app.MapRazorPages()
   .WithStaticAssets();
app.MapHealthChecks("/health/live", new HealthCheckOptions
{
    Predicate = _ => false
});
app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = check => check.Tags.Contains("ready")
});
app.MapSourceSystemEndpoints();
app.MapRiskIndicatorEndpoints();
app.MapAlertEndpoints();
app.MapInvestigationEndpoints();
app.MapEvidenceEndpoints();
app.MapReviewOutcomeEndpoints();

app.Run();

public partial class Program
{
}
