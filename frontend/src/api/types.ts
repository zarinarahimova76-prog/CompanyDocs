// Типы строго соответствуют DTO бэкенда (src/Application/Dtos/Dtos.cs). JSON приходит в camelCase, enum-ы строками.

export type Role =
  | 'SuperAdmin' | 'Director' | 'DeputyDirector' | 'DepartmentHead'
  | 'HRManager' | 'TeamLead' | 'Accountant' | 'Employee'

export type DocumentCategory = 'Financial' | 'HR' | 'Legal' | 'Technical' | 'Management' | 'General' | 'Other'
export type Confidentiality = 'Internal' | 'Confidential' | 'HighlyConfidential'
export type DistributionType = 'SelectedUsers' | 'SelectedRoles' | 'Department' | 'Team' | 'EntireCompany'
export type DeliveryStatus = 'Sent' | 'Viewed' | 'Acknowledged' | 'Revoked'
export type AuditAction =
  | 'DocumentUploaded' | 'DocumentSent' | 'DocumentViewed' | 'DocumentDownloaded' | 'DocumentAcknowledged'
  | 'AccessRevoked' | 'AccessRestored' | 'PermissionsChanged' | 'DocumentDeleted' | 'CommentAdded'

export interface User {
  id: number
  email: string
  fullName: string
  position: string | null
  role: Role
  companyId: number
  departmentId: number | null
  teamId: number | null
  isBlocked: boolean
}

export interface AuthResponse {
  accessToken: string
  accessTokenExpiresAt: string
  refreshToken: string
  refreshTokenExpiresAt: string
  user: User
}

export interface Company { id: number; name: string; description: string | null; allowDocumentComments: boolean }
export interface Invitation { id: number; email: string; role: Role; token: string; expiresAt: string }
export interface CreateCompanyResponse { company: Company; directorInvitation: Invitation }

export interface Department { id: number; name: string; description: string | null; headUserId: number | null; teamCount: number; employeeCount: number }
export interface Team { id: number; departmentId: number; name: string; leadUserId: number | null; employeeCount: number }

export interface Paged<T> { items: T[]; page: number; pageSize: number; totalCount: number; totalPages: number }

export interface Sender { id: number; fullName: string; position: string | null }

export interface DocumentSummary {
  id: number
  title: string
  category: DocumentCategory
  confidentiality: Confidentiality
  distribution: DistributionType
  fileName: string
  sizeBytes: number
  sentAt: string
  sender: Sender
  myStatus: DeliveryStatus | null
  recipientCount: number | null
  viewedCount: number | null
}

export interface Recipient {
  userId: number
  fullName: string
  status: DeliveryStatus
  sentAt: string
  viewedAt: string | null
  downloadedAt: string | null
  acknowledgedAt: string | null
  revokedAt: string | null
}

export interface Permission { targetType: DistributionType; targetId: number; targetRole: string | null }

export interface DocumentDetails {
  id: number
  title: string
  description: string | null
  category: DocumentCategory
  confidentiality: Confidentiality
  distribution: DistributionType
  fileName: string
  contentType: string
  sizeBytes: number
  sentAt: string
  sender: Sender
  isSender: boolean
  myStatus: DeliveryStatus | null
  recipients: Recipient[] | null
  permissions: Permission[] | null
}

export interface AuditLog {
  id: number
  action: AuditAction
  actorUserId: number
  actorName: string
  targetUserId: number | null
  targetName: string | null
  details: string | null
  occurredAt: string
}

export interface AuditEntry extends AuditLog { documentId: number; documentTitle: string }
export interface Comment { id: number; authorId: number; authorName: string; text: string; createdAt: string }

export interface RecipientSelection {
  distribution: DistributionType
  userIds: number[]
  roles: Role[]
  departmentId: number | null
  teamId: number | null
}

export interface ListParams { page?: number; pageSize?: number; sortBy?: string; desc?: boolean }
export interface DocumentListParams extends ListParams {
  category?: DocumentCategory
  confidentiality?: Confidentiality
  status?: DeliveryStatus
  search?: string
  from?: string
  to?: string
}
export interface EmployeeListParams extends ListParams { departmentId?: number; teamId?: number; role?: Role; search?: string }
export interface AuditParams extends ListParams { action?: AuditAction; documentId?: number; search?: string; from?: string; to?: string }
