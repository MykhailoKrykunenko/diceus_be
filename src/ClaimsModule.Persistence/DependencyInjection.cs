using ClaimsModule.Application.Common.Abstractions;
using ClaimsModule.Persistence.Interceptors;
using ClaimsModule.Persistence.Repositories;
using ClaimsModule.Persistence.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ClaimsModule.Persistence;

public static class DependencyInjection
{
    public const string ConnectionStringName = "ClaimsDb";

    public static IServiceCollection AddPersistence(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString(ConnectionStringName)
            ?? throw new InvalidOperationException($"Connection string '{ConnectionStringName}' is not configured.");

        services.AddScoped<AuditingSaveChangesInterceptor>();
        services.AddScoped<PostCommitQueue>();
        services.AddScoped<IPostCommitActions>(sp => sp.GetRequiredService<PostCommitQueue>());

        services.AddDbContext<ClaimsDbContext>((sp, options) =>
        {
            options.UseSqlServer(connectionString, sql =>
            {
                sql.MigrationsAssembly(typeof(ClaimsDbContext).Assembly.FullName);
                sql.EnableRetryOnFailure(maxRetryCount: 5);
            });
            options.AddInterceptors(sp.GetRequiredService<AuditingSaveChangesInterceptor>());
        });

        services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<ClaimsDbContext>());
        services.AddScoped<IClaimNumberGenerator, ClaimNumberGenerator>();
        services.AddScoped<IAuditLogService, AuditLogService>();
        services.AddScoped<IReadStore, ReadStore>();

        services.AddScoped<IClaimRepository, ClaimRepository>();
        services.AddScoped<IPolicyRepository, PolicyRepository>();
        services.AddScoped<ICauseOfLossCodeRepository, CauseOfLossCodeRepository>();
        services.AddScoped<IClaimStatusTransitionRepository, ClaimStatusTransitionRepository>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IReservePostingStore, ReservePostingStore>();
        services.AddScoped<IIdempotencyStore, IdempotencyStore>();
        services.AddScoped<ISlaMonitoringStore, SlaMonitoringStore>();

        return services;
    }
}
