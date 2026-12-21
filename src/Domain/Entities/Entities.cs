using CompanyDocs.Domain.Enums;
using Microsoft.AspNetCore.Identity;

namespace CompanyDocs.Domain.Entities;

public abstract class BaseEntity
{
    public int Id { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

/// <summary>Сущность с оптимистичной блокировкой (конкурентные изменения документов и прав).</summary>
public interface IVersioned { long Version { get; set; } }

public class Company : BaseEntity
{
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    /// <summary>Политика компании: разрешены ли комментарии к документам.</summary>
    public bool AllowDocumentComments { get; set; } = true;
    public List<Department> Departments { get; set; } = [];
}

public class Department : BaseEntity
{
    public int CompanyId { get; set; }
    public Company Company { get; set; } = null!;
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public int? HeadUserId { get; set; }
    public List<Team> Teams { get; set; } = [];
}

public class Team : BaseEntity
{
    public int DepartmentId { get; set; }
    public Department Department { get; set; } = null!;
    public string Name { get; set; } = "";
    public int? LeadUserId { get; set; }
}

public class ApplicationUser : IdentityUser<int>
{
    public int CompanyId { get; set; }
    public Company Company { get; set; } = null!;
    public int? DepartmentId { get; set; }
    public Department? Department { get; set; }
    public int? TeamId { get; set; }
    public Team? Team { get; set; }
    public string FullName { get; set; } = "";
    public string? Position { get; set; }
    public bool IsBlocked { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public class ApplicationRole : IdentityRole<int>
{
    public ApplicationRole() { }
    public ApplicationRole(string name) : base(name) { }
}

public class Document : BaseEntity, IVersioned
{
    public int CompanyId { get; set; }
    public int SenderId { get; set; }
    public ApplicationUser Sender { get; set; } = null!;
    public string Title { get; set; } = "";
    public string? Description { get; set; }
    public DocumentCategory Category { get; set; }
    public ConfidentialityLevel Confidentiality { get; set; }
    public DistributionType Distribution { get; set; }

    public string OriginalFileName { get; set; } = "";
    /// <summary>Ключ файла в хранилище (случайный, не содержит исходного имени).</summary>
    public string StorageKey { get; set; } = "";
    public string ContentType { get; set; } = "";
    public long SizeBytes { get; set; }
    public string Sha256 { get; set; } = "";

    public bool IsDeleted { get; set; }
    public DateTime? DeletedAt { get; set; }
    public long Version { get; set; }

    public List<DocumentRecipient> Recipients { get; set; } = [];
    public List<DocumentPermission> Permissions { get; set; } = [];
}

public class DocumentRecipient : BaseEntity, IVersioned
{
    public int DocumentId { get; set; }
    public Document Document { get; set; } = null!;
    public int RecipientUserId { get; set; }
    public ApplicationUser RecipientUser { get; set; } = null!;
    public DeliveryStatus Status { get; set; } = DeliveryStatus.Sent;
    public DateTime SentAt { get; set; }
    public DateTime? ViewedAt { get; set; }
    public DateTime? DownloadedAt { get; set; }
    /// <summary>Подтверждение получения.</summary>
    public DateTime? AcknowledgedAt { get; set; }
    public DateTime? RevokedAt { get; set; }
    public long Version { get; set; }

    public bool HasAccess => Status != DeliveryStatus.Revoked;

    public void MarkViewed(DateTime now)
    {
        if (!HasAccess) throw new InvalidOperationException("Доступ отозван");
        ViewedAt ??= now;
        if (Status == DeliveryStatus.Sent) Status = DeliveryStatus.Viewed;
    }

    public void MarkDownloaded(DateTime now)
    {
        MarkViewed(now);
        DownloadedAt = now;
    }

    public void Acknowledge(DateTime now)
    {
        MarkViewed(now);
        AcknowledgedAt ??= now;
        Status = DeliveryStatus.Acknowledged;
    }

    public void Revoke(DateTime now)
    {
        Status = DeliveryStatus.Revoked;
        RevokedAt = now;
    }

    /// <summary>Повторная выдача доступа после отзыва: история просмотров сбрасывается.</summary>
    public void Restore(DateTime now)
    {
        Status = DeliveryStatus.Sent;
        SentAt = now;
        ViewedAt = DownloadedAt = AcknowledgedAt = RevokedAt = null;
    }
}

/// <summary>
/// Правило, по которому документ был распространён (кому и как выбрал отправитель).
/// Получатели из правил раскрываются в DocumentRecipient в момент отправки,
/// а доступ определяется только строками DocumentRecipient.
/// </summary>
public class DocumentPermission : BaseEntity
{
    public int DocumentId { get; set; }
    public Document Document { get; set; } = null!;
    public DistributionType TargetType { get; set; }
    /// <summary>Id пользователя / отдела / команды либо 0 для роли и всей компании.</summary>
    public int TargetId { get; set; }
    /// <summary>Имя роли, если TargetType = SelectedRoles.</summary>
    public string TargetRole { get; set; } = "";
    public int GrantedByUserId { get; set; }
}

/// <summary>Журнал действий. Только добавление: изменение и удаление запрещены в DbContext.</summary>
public class DocumentAuditLog
{
    public long Id { get; set; }
    public int CompanyId { get; set; }
    public int? DocumentId { get; set; }
    public Document? Document { get; set; }
    public int ActorUserId { get; set; }
    public AuditAction Action { get; set; }
    public int? TargetUserId { get; set; }
    public string? Details { get; set; }
    public string? IpAddress { get; set; }
    public DateTime OccurredAt { get; set; }
}

public class DocumentComment : BaseEntity
{
    public int DocumentId { get; set; }
    public Document Document { get; set; } = null!;
    public int AuthorId { get; set; }
    public ApplicationUser Author { get; set; } = null!;
    public string Text { get; set; } = "";
}

public class RefreshToken : BaseEntity
{
    public int UserId { get; set; }
    /// <summary>SHA-256 токена: сам токен в базе не хранится.</summary>
    public string TokenHash { get; set; } = "";
    public DateTime ExpiresAt { get; set; }
    public DateTime? RevokedAt { get; set; }
    public string? ReplacedByTokenHash { get; set; }
    public string? CreatedByIp { get; set; }

    public bool IsActive(DateTime now) => RevokedAt is null && ExpiresAt > now;
}

public class Invitation : BaseEntity
{
    public int CompanyId { get; set; }
    public string Email { get; set; } = "";
    public string Role { get; set; } = "";
    public int? DepartmentId { get; set; }
    public int? TeamId { get; set; }
    public int InvitedByUserId { get; set; }
    public string TokenHash { get; set; } = "";
    public DateTime ExpiresAt { get; set; }
    public DateTime? AcceptedAt { get; set; }
}
