using System.Collections.Concurrent;
using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;

namespace LedgerFlow.Tests.Integration;

[CollectionDefinition(Name)]
public sealed class PostgresCollection : ICollectionFixture<PostgresContainerFixture>
{
    public const string Name = "Postgres";
}

public sealed class PostgresContainerFixture : IAsyncLifetime
{
    private readonly ConcurrentBag<string> _createdDatabases = [];
    private PostgreSqlContainer? _container;
    private string _adminConnectionString = string.Empty;
    private bool _usesExternalPostgres;

    public async Task InitializeAsync()
    {
        var external = Environment.GetEnvironmentVariable("LEDGERFLOW_TEST_POSTGRES");
        if (!string.IsNullOrWhiteSpace(external))
        {
            _usesExternalPostgres = true;
            _adminConnectionString = external;
            return;
        }

        _container = new PostgreSqlBuilder("postgres:17-alpine").Build();
        await _container.StartAsync();
        _adminConnectionString = _container.GetConnectionString();
    }

    public async Task<LedgerApiFactory> CreateFactoryAsync(
        TimeProvider? timeProvider = null,
        int maxConcurrentWrites = 32,
        int writeAcquireTimeoutMs = 5000)
    {
        var dbName = $"lf_{Guid.NewGuid():N}";
        await using (var conn = new NpgsqlConnection(_adminConnectionString))
        {
            await conn.OpenAsync();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = $"""CREATE DATABASE "{dbName}";""";
            await cmd.ExecuteNonQueryAsync();
        }

        if (_usesExternalPostgres)
        {
            _createdDatabases.Add(dbName);
        }

        var csBuilder = new NpgsqlConnectionStringBuilder(_adminConnectionString)
        {
            Database = dbName,
        };

        return new LedgerApiFactory(
            csBuilder.ConnectionString,
            timeProvider,
            maxConcurrentWrites,
            writeAcquireTimeoutMs);
    }

    public async Task DisposeAsync()
    {
        if (_container is not null)
        {
            await _container.DisposeAsync();
            return;
        }

        NpgsqlConnection.ClearAllPools();

        if (_createdDatabases.IsEmpty)
        {
            return;
        }

        await using var conn = new NpgsqlConnection(_adminConnectionString);
        await conn.OpenAsync();
        foreach (var dbName in _createdDatabases)
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = $"""DROP DATABASE IF EXISTS "{dbName}" WITH (FORCE);""";
            await cmd.ExecuteNonQueryAsync();
        }
    }
}
