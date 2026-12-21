using CompanyDocs.Application.Abstractions;
using CompanyDocs.Domain.Entities;
using CompanyDocs.Domain.Rules;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CompanyDocs.Infrastructure.Persistence;

public static class DatabaseInitializer
{
    /// <summary>
    /// Применяет миграции (если Database:MigrateOnStartup = true) и создаёт первого SuperAdmin,
    /// если заданы Bootstrap:SuperAdmin:Email и Password и такого пользователя ещё нет.
    /// </summary>
    public static async Task InitializeAsync(IServiceProvider services, CancellationToken ct = default)
    {
        using var scope = services.CreateScope();
        var sp = scope.ServiceProvider;
        var config = sp.GetRequiredService<IConfiguration>();
        var log = sp.GetRequiredService<ILoggerFactory>().CreateLogger("DatabaseInitializer");
        var db = sp.GetRequiredService<AppDbContext>();

        if (config.GetValue<bool>("Database:MigrateOnStartup"))
        {
            log.LogInformation("Применение миграций базы данных");
            await db.Database.MigrateAsync(ct);
        }

        var email = config["Bootstrap:SuperAdmin:Email"];
        var password = config["Bootstrap:SuperAdmin:Password"];
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password)) return;

        var hasAdmin = await (from ur in db.UserRoles join r in db.Roles on ur.RoleId equals r.Id
                              where r.Name == SystemRoles.SuperAdmin select ur.UserId).AnyAsync(ct);
        if (hasAdmin) return;

        var company = new Company { Name = config["Bootstrap:CompanyName"] ?? "CompanyDocs" };
        db.Companies.Add(company);
        await db.SaveChangesAsync(ct);
        await sp.GetRequiredService<IIdentityService>().CreateUserAsync(
            new NewUserData(email, "Super Admin", "Системный администратор", company.Id, null, null), password, SystemRoles.SuperAdmin, ct);
        log.LogInformation("Создан начальный SuperAdmin {Email}", email); // пароль в лог не пишем
    }
}
