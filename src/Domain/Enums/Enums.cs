namespace CompanyDocs.Domain.Enums;

public enum DocumentCategory { Financial = 1, HR, Legal, Technical, Management, General, Other }

public enum ConfidentialityLevel { Internal = 1, Confidential = 2, HighlyConfidential = 3 }

/// <summary>Способ распространения документа.</summary>
public enum DistributionType { SelectedUsers = 1, SelectedRoles, Department, Team, EntireCompany }

public enum DeliveryStatus { Sent = 1, Viewed = 2, Acknowledged = 3, Revoked = 4 }

public enum AuditAction
{
    DocumentUploaded = 1,
    DocumentSent,
    DocumentViewed,
    DocumentDownloaded,
    DocumentAcknowledged,
    AccessRevoked,
    AccessRestored,
    PermissionsChanged,
    DocumentDeleted,
    CommentAdded,
}
