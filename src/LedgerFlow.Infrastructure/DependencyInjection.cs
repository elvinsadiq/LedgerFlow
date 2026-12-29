using LedgerFlow.Core.Accounts;
using LedgerFlow.Core.Checkpoints;
using LedgerFlow.Core.Common;
using LedgerFlow.Core.Entries;
using LedgerFlow.Core.Reports;
using LedgerFlow.Core.Statements;
using LedgerFlow.Infrastructure.Configuration;
using LedgerFlow.Infrastructure.Persistence;
using LedgerFlow.Infrastructure.Persistence.Dapper;
using LedgerFlow.Infrastructure.Persistence.EfCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Npgsql;

namespace LedgerFlow.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddLedgerInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddSingleton<IValidateOptions<PostgresOptions>, PostgresOptionsValidator>();
        services.AddOptions<PostgresOptions>()
            .Bind(configuration.GetSection(PostgresOptions.SectionName))
            .ValidateOnStart();

        services.AddSingleton(TimeProvider.System);

        services.AddSingleton(sp =>
        {
            var options = sp.GetRequiredService<IOptions<PostgresOptions>>().Value;
            return NpgsqlDataSourceFactory.Create(options);
        });

        services.AddDbContext<LedgerDbContext>((sp, options) =>
        {
            var dataSource = sp.GetRequiredService<NpgsqlDataSource>();
            options.UseNpgsql(
                dataSource,
                npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history"));
        });

        services.AddScoped<IUnitOfWork, EfUnitOfWork>();
        services.AddScoped<IAccountCommandStore, EfAccountCommandStore>();
        services.AddScoped<EfJournalCommandStore>();
        services.AddScoped<IJournalCommandStore>(sp => sp.GetRequiredService<EfJournalCommandStore>());
        services.AddScoped<IJournalReversalStore>(sp => sp.GetRequiredService<EfJournalCommandStore>());
        services.AddScoped<IAccountCheckpointStore, EfAccountCheckpointStore>();
        services.AddScoped<CreateAccountHandler>();
        services.AddScoped<PostJournalEntryHandler>();
        services.AddScoped<ReverseJournalEntryHandler>();
        services.AddScoped<CreateAccountCheckpointHandler>();

        services.AddSingleton<IAccountStatementQueries, DapperAccountStatementQueries>();
        services.AddSingleton<ILedgerReportQueries, DapperLedgerReportQueries>();
        services.AddSingleton<IHistoricalBalanceQueries, DapperHistoricalBalanceQueries>();
        services.AddSingleton<GetAccountStatementHandler>();
        services.AddSingleton<LedgerReportService>();
        services.AddSingleton<GetHistoricalBalanceHandler>();

        return services;
    }
}
