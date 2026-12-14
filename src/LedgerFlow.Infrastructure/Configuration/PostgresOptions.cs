namespace LedgerFlow.Infrastructure.Configuration;

public sealed class PostgresOptions
{
    public const string SectionName = "Postgres";

    public string ConnectionString { get; set; } = string.Empty;
    public int CommandTimeoutSeconds { get; set; } = 15;
    public int MaxPoolSize { get; set; } = 64;
    public int MaxConcurrentWrites { get; set; } = 32;
    public int WriteAcquireTimeoutMs { get; set; } = 2000;
    public bool AutoMigrateOnStartup { get; set; }
}
