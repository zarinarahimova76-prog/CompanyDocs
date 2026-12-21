using CompanyDocs.Domain.Enums;

namespace CompanyDocs.Application.Dtos;

// ---- аутентификация
public sealed record LoginRequest(string Email, string Password);
public sealed record RefreshRequest(string RefreshToken);
public sealed record AcceptInvitationRequest(string Token, string FullName, string Password);
public sealed record UserDto(int Id, string Email, string FullName, string? Position, string Role,
    int CompanyId, int? DepartmentId, int? TeamId, bool IsBlocked);
public sealed record AuthResponse(string AccessToken, DateTime AccessTokenExpiresAt,
    string RefreshToken, DateTime RefreshTokenExpiresAt, UserDto User);

// ---- компания и структура
public sealed record CompanyDto(int Id, string Name, string? Description, bool AllowDocumentComments);
public sealed record CreateCompanyRequest(string Name, string? Description, string DirectorEmail);
public sealed record CreateCompanyResponse(CompanyDto Company, InvitationDto DirectorInvitation);
public sealed record UpdateCompanyRequest(string Name, string? Description, bool AllowDocumentComments);

public sealed record DepartmentDto(int Id, string Name, string? Description, int? HeadUserId, int TeamCount, int EmployeeCount);
public sealed record SaveDepartmentRequest(string Name, string? Description, int? HeadUserId);

public sealed record TeamDto(int Id, int DepartmentId, string Name, int? LeadUserId, int EmployeeCount);
public sealed record SaveTeamRequest(int DepartmentId, string Name, int? LeadUserId);

// ---- сотрудники
public sealed record InviteEmployeeRequest(string Email, string Role, int? DepartmentId, int? TeamId);
/// <summary>Токен приглашения возвращается один раз. Отправка письма не входит в первую версию.</summary>
public sealed record InvitationDto(int Id, string Email, string Role, string Token, DateTime ExpiresAt);
public sealed record UpdateEmployeeRequest(string FullName, string? Position, int? DepartmentId, int? TeamId);
public sealed record ChangeRoleRequest(string Role);

public sealed class EmployeeListQuery : Common.PageQuery
{
    public int? DepartmentId { get; set; }
    public int? TeamId { get; set; }
    public string? Role { get; set; }
    public string? Search { get; set; }
}

// ---- документы
public sealed record SenderDto(int Id, string FullName, string? Position);

public sealed class RecipientSelection
{
    public DistributionType Distribution { get; set; }
    public List<int> UserIds { get; set; } = [];
    public List<string> Roles { get; set; } = [];
    public int? DepartmentId { get; set; }
    public int? TeamId { get; set; }
}

public sealed class CreateDocumentCommand
{
    public string Title { get; set; } = "";
    public string? Description { get; set; }
    public DocumentCategory Category { get; set; } = DocumentCategory.General;
    public ConfidentialityLevel Confidentiality { get; set; } = ConfidentialityLevel.Internal;
    public RecipientSelection Recipients { get; set; } = new();

    public Stream? FileContent { get; set; }
    public string FileName { get; set; } = "";
    public string ContentType { get; set; } = "";
    public long FileLength { get; set; }
}

public sealed record DocumentSummaryDto(int Id, string Title, DocumentCategory Category, ConfidentialityLevel Confidentiality,
    DistributionType Distribution, string FileName, long SizeBytes, DateTime SentAt, SenderDto Sender,
    DeliveryStatus? MyStatus, int? RecipientCount, int? ViewedCount);

public sealed record RecipientDto(int UserId, string FullName, DeliveryStatus Status, DateTime SentAt,
    DateTime? ViewedAt, DateTime? DownloadedAt, DateTime? AcknowledgedAt, DateTime? RevokedAt);

public sealed record PermissionDto(DistributionType TargetType, int TargetId, string? TargetRole);

public sealed record DocumentDetailsDto(int Id, string Title, string? Description, DocumentCategory Category,
    ConfidentialityLevel Confidentiality, DistributionType Distribution, string FileName, string ContentType,
    long SizeBytes, DateTime SentAt, SenderDto Sender, bool IsSender, DeliveryStatus? MyStatus,
    IReadOnlyList<RecipientDto>? Recipients, IReadOnlyList<PermissionDto>? Permissions);

public sealed class DocumentListQuery : Common.PageQuery
{
    public DocumentCategory? Category { get; set; }
    public ConfidentialityLevel? Confidentiality { get; set; }
    public DeliveryStatus? Status { get; set; }
    public string? Search { get; set; }
    public DateTime? From { get; set; }
    public DateTime? To { get; set; }
}

public sealed record AuditLogDto(long Id, AuditAction Action, int ActorUserId, string ActorName, int? TargetUserId,
    string? TargetName, string? Details, DateTime OccurredAt);

/// <summary>Запись сводного журнала: действия по документам, отправленным текущим пользователем.</summary>
public sealed record AuditEntryDto(long Id, AuditAction Action, int DocumentId, string DocumentTitle, int ActorUserId,
    string ActorName, int? TargetUserId, string? TargetName, string? Details, DateTime OccurredAt);

public sealed class AuditQuery : Common.PageQuery
{
    public AuditAction? Action { get; set; }
    public int? DocumentId { get; set; }
    public string? Search { get; set; }
    public DateTime? From { get; set; }
    public DateTime? To { get; set; }
}

public sealed record AddCommentRequest(string Text);
public sealed record CommentDto(int Id, int AuthorId, string AuthorName, string Text, DateTime CreatedAt);

public sealed class DownloadResult : IAsyncDisposable
{
    public required Stream Content { get; init; }
    public required string FileName { get; init; }
    public required string ContentType { get; init; }
    public long Length { get; init; }
    public ValueTask DisposeAsync() => Content.DisposeAsync();
}
