using CompanyDocs.Application.Abstractions;
using CompanyDocs.Application.Services;
using CompanyDocs.Domain.Entities;
using CompanyDocs.Infrastructure.Identity;
using CompanyDocs.Infrastructure.Persistence;
using CompanyDocs.Infrastructure.Storage;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace CompanyDocs.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration config)
    {
        services.TryAddSingleton(TimeProvider.System);

        var connection = config.GetConnectionString("Default")
                         ?? throw new InvalidOperationException("Не задана строка подключения ConnectionStrings:Default.");
        services.AddDbContext<AppDbContext>(o => o.UseNpgsql(connection));
        services.AddScoped<IAppDbContext>(sp => sp.GetRequiredService<AppDbContext>());

        services.AddIdentityCore<ApplicationUser>(o =>
            {
                o.User.RequireUniqueEmail = true;
                o.Password.RequiredLength = 10;
                o.Password.RequireDigit = true;
                o.Password.RequireLowercase = true;
                o.Password.RequireUppercase = true;
                o.Password.RequireNonAlphanumeric = false;
                o.Lockout.AllowedForNewUsers = true;
                o.Lockout.MaxFailedAccessAttempts = 5;
                o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            })
            .AddRoles<ApplicationRole>()
            .AddEntityFrameworkStores<AppDbContext>();
        services.AddScoped<IIdentityService, IdentityService>();

        services.AddOptions<JwtOptions>().Bind(config.GetSection(JwtOptions.Section))
            .Validate(o => o.SigningKey.Length >= 32, "Jwt:SigningKey должен содержать не менее 32 символов (задайте через User Secrets или переменную окружения Jwt__SigningKey).")
            .ValidateOnStart();
        services.AddSingleton<ITokenService, JwtTokenService>();

        services.Configure<FileStorageOptions>(config.GetSection(FileStorageOptions.Section));
        services.AddSingleton<IFileStorageService, LocalFileStorageService>();
        services.Configure<DocumentOptions>(config.GetSection("Documents"));
        return services;
    }
}
