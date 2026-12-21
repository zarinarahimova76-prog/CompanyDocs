import type {
  AuditAction, Confidentiality, DeliveryStatus, DistributionType, DocumentCategory, Role,
} from '@/api/types'

export const CATEGORY_LABELS: Record<DocumentCategory, string> = {
  Financial: 'Финансы', HR: 'Кадры', Legal: 'Юридические', Technical: 'Технические',
  Management: 'Управление', General: 'Общие', Other: 'Прочее',
}

export const CONFIDENTIALITY_LABELS: Record<Confidentiality, string> = {
  Internal: 'Внутренний', Confidential: 'Конфиденциальный', HighlyConfidential: 'Строго конфиденциальный',
}

export const DISTRIBUTION_LABELS: Record<DistributionType, string> = {
  SelectedUsers: 'Выбранные сотрудники', SelectedRoles: 'По ролям', Department: 'Отдел',
  Team: 'Команда', EntireCompany: 'Вся компания',
}

export const STATUS_LABELS: Record<DeliveryStatus, string> = {
  Sent: 'Новый', Viewed: 'Просмотрен', Acknowledged: 'Подтверждён', Revoked: 'Доступ отозван',
}

export const AUDIT_LABELS: Record<AuditAction, string> = {
  DocumentUploaded: 'Загрузил документ', DocumentSent: 'Отправил документ', DocumentViewed: 'Открыл документ',
  DocumentDownloaded: 'Скачал документ', DocumentAcknowledged: 'Подтвердил получение', AccessRevoked: 'Отозвал доступ',
  AccessRestored: 'Вернул доступ', PermissionsChanged: 'Изменил получателей', DocumentDeleted: 'Удалил документ',
  CommentAdded: 'Оставил комментарий',
}

export const ROLE_LABELS: Record<Role, string> = {
  SuperAdmin: 'Суперадминистратор', Director: 'Директор', DeputyDirector: 'Заместитель директора',
  DepartmentHead: 'Руководитель отдела', HRManager: 'HR-менеджер', TeamLead: 'Руководитель команды',
  Accountant: 'Бухгалтер', Employee: 'Сотрудник',
}

/** Ранги совпадают с бэкендом (SystemRoles.Rank). Используются только для подсказок в интерфейсе: решение принимает сервер. */
export const ROLE_RANK: Record<Role, number> = {
  SuperAdmin: 100, Director: 90, DeputyDirector: 80, DepartmentHead: 60, HRManager: 50, TeamLead: 40, Accountant: 30, Employee: 10,
}

export const ROLES: Role[] = ['Director', 'DeputyDirector', 'DepartmentHead', 'HRManager', 'TeamLead', 'Accountant', 'Employee']

export const ALLOWED_EXTENSIONS = ['pdf', 'docx', 'xlsx', 'pptx', 'doc', 'xls', 'ppt', 'odt', 'ods', 'txt', 'csv', 'png', 'jpg', 'jpeg']
export const MAX_FILE_BYTES = 25 * 1024 * 1024
