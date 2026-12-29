using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace LedgerFlow.Tests.Integration;

public sealed class LedgerApiFactory(
    string connectionString,
    TimeProvider? timeProvider = null,
    int maxConcurrentWrites = 32,
    int writeAcquireTimeoutMs = 5000) : WebApplicationFactory<Program>
{
    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Production");

        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Postgres:ConnectionString"] = connectionString,
                ["Postgres:AutoMigrateOnStartup"] = "true",
                ["Postgres:MaxPoolSize"] = "64",
                ["Postgres:CommandTimeoutSeconds"] = "15",
                ["Postgres:MaxConcurrentWrites"] = maxConcurrentWrites.ToString(CultureInfo.InvariantCulture),
                ["Postgres:WriteAcquireTimeoutMs"] = writeAcquireTimeoutMs.ToString(CultureInfo.InvariantCulture),
            });
        });

        if (timeProvider is not null)
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton(timeProvider);
            });
        }
    }
}
