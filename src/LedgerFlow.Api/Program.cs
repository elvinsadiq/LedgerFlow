using System.Text.Json;
using System.Text.Json.Serialization;
using LedgerFlow.Api.Concurrency;
using LedgerFlow.Api.Endpoints;
using LedgerFlow.Infrastructure;
using LedgerFlow.Infrastructure.Configuration;
using LedgerFlow.Infrastructure.Persistence.EfCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<HostOptions>(options =>
{
    options.ShutdownTimeout = TimeSpan.FromSeconds(15);
});

builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
});

builder.Services.AddProblemDetails();
builder.Services.AddSingleton<WriteConcurrencyGate>();
builder.Services.AddLedgerInfrastructure(builder.Configuration);

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();

var postgresOptions = app.Services.GetRequiredService<IOptions<PostgresOptions>>().Value;
if (postgresOptions.AutoMigrateOnStartup)
{
    await using var scope = app.Services.CreateAsyncScope();
    var dbContext = scope.ServiceProvider.GetRequiredService<LedgerDbContext>();
    await dbContext.Database.MigrateAsync();
}

app.MapHealthEndpoints();
app.MapAccountEndpoints();
app.MapEntryEndpoints();
app.MapStatementEndpoints();
app.MapCheckpointEndpoints();
app.MapReportEndpoints();

await app.RunAsync();

public partial class Program;
