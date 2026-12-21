using CompanyDocs.Domain.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace CompanyDocs.Application.Abstractions;

/// <summary>Доступ к данным. Отдельные репозитории не нужны: DbContext уже реализует Unit of Work.</summary>
public interface IAppDbContext
{
    DbSet<Company> Companies { get; }
    DbSet<Department> Departments { get; }
    DbSet<Team> Teams { get; }
    DbSet<ApplicationUser> Users { get; }
    DbSet<ApplicationRole> Roles { get; }
    DbSet<IdentityUserRole<int>> UserRoles { get; }
    DbSet<Document> Documents { get; }
    DbSet<DocumentRecipient> DocumentRecipients { get; }
    DbSet<DocumentPermission> DocumentPermissions { get; }
    DbSet<DocumentAuditLog> AuditLogs { get; }
    DbSet<DocumentComment> Comments { get; }
    DbSet<RefreshToken> RefreshTokens { get; }
    DbSet<Invitation> Invitations { get; }
    Task<int> SaveChangesAsync(CancellationToken ct = default);
}

public interface ICurrentUser
{
    int? UserId { get; }
    string? IpAddress { get; }
}

public sealed record StoredFile(string Key, long SizeBytes, string Sha256);

/// <summary>Хранилище файлов. Первая реализация — локальный диск, позже можно заменить на S3.</summary>
public interface IFileStorageService
{
    Task<StoredFile> SaveAsync(Stream content, int companyId, CancellationToken ct = default);
    Task<Stream> OpenReadAsync(string key, CancellationToken ct = default);
    Task DeleteAsync(string key, CancellationToken ct = default);
}

public enum CredentialStatus { Success, Invalid, LockedOut, Blocked }
public sealed record CredentialResult(CredentialStatus Status, int? UserId);
public sealed record NewUserData(string Email, string FullName, string? Position, int CompanyId, int? DepartmentId, int? TeamId);

/// <summary>Операции ASP.NET Core Identity, скрытые от прикладного слоя.</summary>
public interface IIdentityService
{
    Task<int> CreateUserAsync(NewUserData data, string password, string role, CancellationToken ct = default);
    Task<CredentialResult> CheckCredentialsAsync(string email, string password, CancellationToken ct = default);
    Task SetRoleAsync(int userId, string role, CancellationToken ct = default);
    Task SetBlockedAsync(int userId, bool blocked, CancellationToken ct = default);
    Task<string> GetSecurityStampAsync(int userId, CancellationToken ct = default);
}

public sealed record AccessTokenResult(string Token, DateTime ExpiresAt);

public interface ITokenService
{
    AccessTokenResult CreateAccessToken(int userId, string email, string role, int companyId, string securityStamp);
    TimeSpan RefreshTokenLifetime { get; }
}
