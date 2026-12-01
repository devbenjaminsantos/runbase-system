using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;
using RunBase.Application.Auth;
using RunBase.Application.Clients;
using RunBase.Application.Dashboard;
using RunBase.Application.Notifications;
using RunBase.Application.Orders;
using RunBase.Application.Plans;
using RunBase.Application.Security;
using RunBase.Infrastructure.Auth;
using RunBase.Infrastructure.Clients;
using RunBase.Infrastructure.Dashboard;
using RunBase.Infrastructure.Notifications;
using RunBase.Infrastructure.Orders;
using RunBase.Infrastructure.Persistence;
using RunBase.Infrastructure.Plans;
using RunBase.Infrastructure.Security;

namespace RunBase.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("DefaultConnection");

        if (!string.IsNullOrWhiteSpace(connectionString))
        {
            services.AddDbContext<RunBaseDbContext>(options =>
                options.UseNpgsql(
                    connectionString,
                    npgsqlOptions => npgsqlOptions.EnableRetryOnFailure()));

            services.AddScoped<IClientRepository, EfClientRepository>();
            services.AddScoped<INotificationCampaignRepository, EfNotificationCampaignRepository>();
            services.AddScoped<INotificationAudienceReader, EfNotificationAudienceReader>();
            services.AddScoped<IOrderRepository, EfOrderRepository>();
            services.AddScoped<IDashboardReadModel, EfDashboardReadModel>();
            services.AddScoped<IPlanRepository, EfPlanRepository>();
            services.AddScoped<ISensitiveDataAuditRepository, EfSensitiveDataAuditRepository>();
            services.AddScoped<IUserRepository, EfUserRepository>();
            services.AddScoped<IRefreshTokenRepository, EfRefreshTokenRepository>();
        }
        else
        {
            services.AddSingleton<InMemoryClientRepository>();
            services.AddSingleton<IClientRepository>(services => services.GetRequiredService<InMemoryClientRepository>());
            services.AddSingleton<INotificationAudienceReader>(services => services.GetRequiredService<InMemoryClientRepository>());
            services.AddSingleton<INotificationCampaignRepository, InMemoryNotificationCampaignRepository>();
            services.AddSingleton<IOrderRepository, InMemoryOrderRepository>();
            services.AddScoped<IDashboardReadModel, InMemoryDashboardReadModel>();
            services.AddSingleton<IPlanRepository, InMemoryPlanRepository>();
            services.AddSingleton<ISensitiveDataAuditRepository, InMemorySensitiveDataAuditRepository>();
            services.AddSingleton<IUserRepository, InMemoryUserRepository>();
            services.AddSingleton<IRefreshTokenRepository, InMemoryRefreshTokenRepository>();
        }

        services.Configure<BootstrapOptions>(configuration.GetSection(BootstrapOptions.SectionName));
        services.Configure<JwtOptions>(configuration.GetSection(JwtOptions.SectionName));
        var requiresPersistentKey = !string.IsNullOrWhiteSpace(connectionString);
        services.AddOptions<SensitiveDataProtectionOptions>()
            .Bind(configuration.GetSection(SensitiveDataProtectionOptions.SectionName))
            .Validate(
                options => options.HasValidKey(requiresPersistentKey),
                "Security:SensitiveData:Key must be a Base64-encoded 32-byte key when configured or when PostgreSQL is used.")
            .ValidateOnStart();
        services.AddSingleton<IPasswordHasher, Pbkdf2PasswordHasher>();
        services.AddSingleton<ISetupKeyValidator, ConfiguredSetupKeyValidator>();
        services.AddSingleton<ISensitiveDataProtector, AesGcmSensitiveDataProtector>();
        services.AddSingleton<IAccessTokenService, JwtAccessTokenService>();
        services.AddSingleton<IRefreshTokenService, RandomRefreshTokenService>();

        return services;
    }
}
