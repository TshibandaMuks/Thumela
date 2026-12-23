using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.EntityFrameworkCore;
using Serilog;
using Thumela.Api.Auth;
using Thumela.Api.Endpoints;
using Thumela.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSerilog((services, logger) => logger
    .ReadFrom.Configuration(builder.Configuration)
    .ReadFrom.Services(services)
    .Enrich.FromLogContext());

var connectionString = builder.Configuration.GetConnectionString("Default")
    ?? throw new InvalidOperationException(
        "ConnectionStrings:Default is not set. Copy .env.example to .env and run through Compose, "
        + "or set the ConnectionStrings__Default environment variable.");

builder.Services.AddThumelaPersistence(connectionString);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<IApplicationContext, SeededApplicationContext>();

builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();

builder.Services.AddHealthChecks()
    .AddCheck<DatabaseHealthCheck>("postgresql", tags: ["ready"]);

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseSerilogRequestLogging();

app.MapOpenApi();

// Development migrates on start-up so Compose needs no separate step. A hosted deployment never
// does: instances start together, and the application's database user must not alter the schema
// (SEC-7). There, a migration bundle runs once in the pipeline as a different user.
if (app.Environment.IsDevelopment())
{
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<ThumelaDbContext>().Database.MigrateAsync();
}

// Liveness deliberately runs no checks. If it touched the database, a database outage would
// restart every instance and recover nothing, turning a recoverable outage into a crash loop.
app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });

app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = check => check.Tags.Contains("ready"),
});

app.MapEndpointRoutes();
app.MapEventRoutes();

await app.RunAsync();

// WebApplicationFactory needs a public entry-point type to boot the real application in
// integration tests; top-level statements generate an internal one.
public partial class Program;
