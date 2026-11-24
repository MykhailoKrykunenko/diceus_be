using ClaimsModule.Application.Common.Abstractions;
using ClaimsModule.Infrastructure.BackgroundJobs;
using Hangfire;
using Hangfire.SqlServer;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ClaimsModule.Infrastructure;

/// <summary>External services: Hangfire jobs now; blob storage (IStorageService) comes next.</summary>
public static class DependencyInjection
{
    public const string BackgroundJobsEnabledKey = "BackgroundJobs:Enabled";

    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton(TimeProvider.System);

        if (!configuration.GetValue(BackgroundJobsEnabledKey, true))
        {
            services.AddScoped<IGlPostingScheduler, DisabledGlPostingScheduler>();
            return services;
        }

        var connectionString = configuration.GetConnectionString("ClaimsDb")
            ?? throw new InvalidOperationException("Connection string 'ClaimsDb' is not configured.");

        // Hangfire keeps its own tables in the HangFire schema of the same database and creates them itself.
        services.AddHangfire(cfg => cfg
            .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
            .UseSimpleAssemblyNameTypeSerializer()
            .UseRecommendedSerializerSettings()
            .UseSqlServerStorage(connectionString, new SqlServerStorageOptions
            {
                SchemaName = "HangFire",
                PrepareSchemaIfNecessary = true,
                QueuePollInterval = TimeSpan.FromSeconds(5)
            }));
        services.AddHangfireServer(options => options.WorkerCount = 2);

        services.AddScoped<PostGlReserveChangeJob>();
        services.AddScoped<IGlPostingScheduler, HangfireGlPostingScheduler>();
        return services;
    }
}
