using Microsoft.Extensions.Options;
using Npgsql;

namespace LedgerFlow.Infrastructure.Configuration;

internal sealed class PostgresOptionsValidator : IValidateOptions<PostgresOptions>
{
    public ValidateOptionsResult Validate(string? name, PostgresOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.ConnectionString))
        {
            return ValidateOptionsResult.Fail("Postgres:ConnectionString must be configured.");
        }

        try
        {
            var builder = new NpgsqlConnectionStringBuilder(options.ConnectionString);
            if (string.IsNullOrWhiteSpace(builder.Host) || string.IsNullOrWhiteSpace(builder.Database))
            {
                return ValidateOptionsResult.Fail("Postgres:ConnectionString must include Host and Database.");
            }
        }
        catch (ArgumentException ex)
        {
            return ValidateOptionsResult.Fail($"Postgres:ConnectionString is invalid: {ex.Message}");
        }

        if (options.CommandTimeoutSeconds is < 1 or > 120)
        {
            return ValidateOptionsResult.Fail("Postgres:CommandTimeoutSeconds must be between 1 and 120.");
        }

        if (options.MaxPoolSize is < 1 or > 512)
        {
            return ValidateOptionsResult.Fail("Postgres:MaxPoolSize must be between 1 and 512.");
        }

        if (options.MaxConcurrentWrites is < 1 or > 256)
        {
            return ValidateOptionsResult.Fail("Postgres:MaxConcurrentWrites must be between 1 and 256.");
        }

        if (options.WriteAcquireTimeoutMs is < 50 or > 30000)
        {
            return ValidateOptionsResult.Fail("Postgres:WriteAcquireTimeoutMs must be between 50 and 30000.");
        }

        return ValidateOptionsResult.Success;
    }
}
