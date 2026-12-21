using CompanyDocs.Application.Abstractions;
using CompanyDocs.Domain.Entities;
using CompanyDocs.Domain.Enums;
using CompanyDocs.Domain.Rules;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace CompanyDocs.Infrastructure.Persistence;

public class AppDbContext(DbContextOptions<AppDbContext> options, TimeProvider clock)
    : IdentityDbContext<ApplicationUser, ApplicationRole, int>(options), IAppDbContext
{
    public DbSet<Company> Companies => Set<Company>();
    public DbSet<Department> Departments => Set<Department>();
    public DbSet<Team> Teams => Set<Team>();
    public DbSet<Document> Documents => Set<Document>();
    public DbSet<DocumentRecipient> DocumentRecipients => Set<DocumentRecipient>();
    public DbSet<DocumentPermission> DocumentPermissions => Set<DocumentPermission>();
    public DbSet<DocumentAuditLog> AuditLogs => Set<DocumentAuditLog>();
    public DbSet<DocumentComment> Comments => Set<DocumentComment>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<Invitation> Invitations => Set<Invitation>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);

        // Переименовываем таблицы Identity и заводим базовые роли (id фиксированы, чтобы миграции были детерминированы).
        builder.Entity<ApplicationUser>().ToTable("Users");
        builder.Entity<ApplicationRole>().ToTable("Roles");
        builder.Entity<IdentityUserRole<int>>().ToTable("UserRoles");
        builder.Entity<IdentityUserClaim<int>>().ToTable("UserClaims");
        builder.Entity<IdentityUserLogin<int>>().ToTable("UserLogins");
        builder.Entity<IdentityUserToken<int>>().ToTable("UserTokens");
        builder.Entity<IdentityRoleClaim<int>>().ToTable("RoleClaims");

        var roles = SystemRoles.All.Select((name, i) => new ApplicationRole(name)
        {
            Id = i + 1,
            NormalizedName = name.ToUpperInvariant(),
            ConcurrencyStamp = $"role-{i + 1}",
        });
        builder.Entity<ApplicationRole>().HasData(roles);
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder b)
    {
        // Все даты — UTC (для PostgreSQL это timestamptz, Kind возвращается как Utc).
        b.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
        b.Properties<DocumentCategory>().HaveConversion<string>().HaveMaxLength(32);
        b.Properties<ConfidentialityLevel>().HaveConversion<string>().HaveMaxLength(32);
        b.Properties<DistributionType>().HaveConversion<string>().HaveMaxLength(32);
        b.Properties<DeliveryStatus>().HaveConversion<string>().HaveMaxLength(32);
        b.Properties<AuditAction>().HaveConversion<string>().HaveMaxLength(48);
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        Stamp();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        Stamp();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    void Stamp()
    {
        var now = clock.GetUtcNow().UtcDateTime;
        foreach (var e in ChangeTracker.Entries().ToList())
        {
            // Журнал аудита — только добавление.
            if (e.Entity is DocumentAuditLog && e.State is EntityState.Modified or EntityState.Deleted)
                throw new InvalidOperationException("Журнал аудита нельзя изменять или удалять.");

            switch (e.Entity)
            {
                case BaseEntity b:
                    if (e.State == EntityState.Added) b.CreatedAt = b.UpdatedAt = now;
                    else if (e.State == EntityState.Modified) b.UpdatedAt = now;
                    break;
                case ApplicationUser u:
                    if (e.State == EntityState.Added) u.CreatedAt = u.UpdatedAt = now;
                    else if (e.State == EntityState.Modified) u.UpdatedAt = now;
                    break;
            }

            if (e.Entity is IVersioned && e.State == EntityState.Modified)
            {
                var p = e.Property(nameof(IVersioned.Version));
                p.CurrentValue = (long)p.OriginalValue! + 1; // оптимистичная блокировка
            }
        }
    }
}

public sealed class UtcDateTimeConverter() : ValueConverter<DateTime, DateTime>(
    v => v.Kind == DateTimeKind.Utc ? v : v.ToUniversalTime(),
    v => DateTime.SpecifyKind(v, DateTimeKind.Utc));
