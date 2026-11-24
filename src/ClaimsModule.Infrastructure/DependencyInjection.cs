using ClaimsModule.Application.Common.Abstractions;
using ClaimsModule.Infrastructure.BackgroundJobs;
using ClaimsModule.Infrastructure.Storage;
using Hangfire;
using Hangfire.SqlServer;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ClaimsModule.Infrastructure;

/// <summary>External services: document storage and Hangfire jobs.</summary>
public static class DependencyInjection
{
    public const string BackgroundJobsEnabledKey = "BackgroundJobs:Enabled";

    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton(TimeProvider.System);
        AddStorage(services, configuration);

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
        services.AddScoped<SlaMonitoringJob>();
        services.AddScoped<IGlPostingScheduler, HangfireGlPostingScheduler>();
        return services;
    }

    /// <summary>Registers the recurring jobs (spec 12: both are registered at application start).</summary>
    public static void RegisterRecurringJobs(IServiceProvider services, IConfiguration configuration)
    {
        if (!configuration.GetValue(BackgroundJobsEnabledKey, true))
        {
            return;
        }

        services.GetRequiredService<IRecurringJobManager>().AddOrUpdate<SlaMonitoringJob>(
            SlaMonitoringJob.RecurringJobId,
            job => job.ExecuteAsync(CancellationToken.None),
            SlaMonitoringJob.Schedule,
            new RecurringJobOptions { TimeZone = TimeZoneInfo.Utc });
    }

    private static void AddStorage(IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection(StorageOptions.Section);
        services.Configure<StorageOptions>(section);
        var provider = section.GetValue(nameof(StorageOptions.Provider), StorageProvider.LocalFileSystem);

        if (provider == StorageProvider.AzureBlob)
        {
            services.AddSingleton<IStorageService, AzureBlobStorageService>();
        }
        else
        {
            services.AddDataProtection();
            services.AddSingleton<LocalFileSystemStorageService>();
            services.AddSingleton<IStorageService>(sp => sp.GetRequiredService<LocalFileSystemStorageService>());
        }
    }
}
