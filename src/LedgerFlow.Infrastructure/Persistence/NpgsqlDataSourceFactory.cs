using LedgerFlow.Infrastructure.Configuration;
using Npgsql;

namespace LedgerFlow.Infrastructure.Persistence;

internal static class NpgsqlDataSourceFactory
{
    public static NpgsqlDataSource Create(PostgresOptions options)
    {
        var csBuilder = new NpgsqlConnectionStringBuilder(options.ConnectionString)
        {
            MaxPoolSize = options.MaxPoolSize,
            CommandTimeout = options.CommandTimeoutSeconds,
            Timeout = 10,
            KeepAlive = 30,
        };

        // Sharing one NpgsqlDataSource across EF Core writes and Dapper reads keeps all SQL under a single connection pool.
        return new NpgsqlDataSourceBuilder(csBuilder.ConnectionString).Build();
    }
}
