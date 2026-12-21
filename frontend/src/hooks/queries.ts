import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import * as docs from '@/api/documents'
import * as org from '@/api/organization'
import type {
  AuditParams, DocumentListParams, EmployeeListParams, RecipientSelection, Role,
} from '@/api/types'

export const keys = {
  received: (p: DocumentListParams) => ['documents', 'received', p] as const,
  sent: (p: DocumentListParams) => ['documents', 'sent', p] as const,
  document: (id: number) => ['documents', 'detail', id] as const,
  history: (id: number) => ['documents', 'history', id] as const,
  comments: (id: number) => ['documents', 'comments', id] as const,
  audit: (p: AuditParams) => ['audit', p] as const,
  departments: ['departments'] as const,
  teams: (departmentId?: number) => ['teams', departmentId ?? 'all'] as const,
  employees: (p: EmployeeListParams) => ['employees', 'list', p] as const,
  employee: (id: number) => ['employees', 'detail', id] as const,
  company: (id: number) => ['company', id] as const,
}

// ---- документы
export const useReceived = (p: DocumentListParams, enabled = true) =>
  useQuery({ queryKey: keys.received(p), queryFn: () => docs.listReceived(p), placeholderData: keepPreviousData, enabled, meta: { silent: true } })
export const useSent = (p: DocumentListParams, enabled = true) =>
  useQuery({ queryKey: keys.sent(p), queryFn: () => docs.listSent(p), placeholderData: keepPreviousData, enabled, meta: { silent: true } })
export const useDocument = (id: number) =>
  useQuery({ queryKey: keys.document(id), queryFn: () => docs.getDocument(id), meta: { silent: true }, retry: false })
export const useHistory = (id: number, enabled: boolean) =>
  useQuery({ queryKey: keys.history(id), queryFn: () => docs.getHistory(id, { pageSize: 100 }), enabled, meta: { silent: true } })
export const useComments = (id: number, enabled: boolean) =>
  useQuery({ queryKey: keys.comments(id), queryFn: () => docs.getComments(id), enabled, meta: { silent: true } })
export const useAudit = (p: AuditParams) =>
  useQuery({ queryKey: keys.audit(p), queryFn: () => docs.listAudit(p), placeholderData: keepPreviousData, meta: { silent: true } })

/** После любого изменения документа обновляем списки, карточку, историю и журнал. */
export function useInvalidateDocuments() {
  const qc = useQueryClient()
  return () => Promise.all([
    qc.invalidateQueries({ queryKey: ['documents'] }),
    qc.invalidateQueries({ queryKey: ['audit'] }),
  ])
}

export function useAcknowledge(id: number) {
  const invalidate = useInvalidateDocuments()
  return useMutation({ mutationFn: () => docs.acknowledge(id), onSuccess: invalidate })
}
export function useDeleteDocument() {
  const invalidate = useInvalidateDocuments()
  return useMutation({ mutationFn: (id: number) => docs.deleteDocument(id), onSuccess: invalidate })
}
export function useRevokeRecipient(id: number) {
  const invalidate = useInvalidateDocuments()
  return useMutation({ mutationFn: (userId: number) => docs.revokeRecipient(id, userId), onSuccess: invalidate })
}
export function useAddRecipients(id: number) {
  const invalidate = useInvalidateDocuments()
  return useMutation({ mutationFn: (s: RecipientSelection) => docs.addRecipients(id, s), onSuccess: invalidate })
}
export function useAddComment(id: number) {
  const invalidate = useInvalidateDocuments()
  return useMutation({ mutationFn: (text: string) => docs.addComment(id, text), onSuccess: invalidate })
}

// ---- организация
export const useCompany = (id: number) => useQuery({ queryKey: keys.company(id), queryFn: () => org.getCompany(id), meta: { silent: true } })
export const useDepartments = () => useQuery({ queryKey: keys.departments, queryFn: org.listDepartments, staleTime: 60_000, meta: { silent: true } })
export const useTeams = (departmentId?: number, enabled = true) =>
  useQuery({ queryKey: keys.teams(departmentId), queryFn: () => org.listTeams(departmentId), enabled, staleTime: 60_000, meta: { silent: true } })
export const useEmployees = (p: EmployeeListParams, enabled = true) =>
  useQuery({ queryKey: keys.employees(p), queryFn: () => org.listEmployees(p), placeholderData: keepPreviousData, enabled, meta: { silent: true } })
export const useEmployee = (id: number | null | undefined) =>
  useQuery({ queryKey: keys.employee(id ?? 0), queryFn: () => org.getEmployee(id!), enabled: !!id, staleTime: 60_000, meta: { silent: true } })

export function useInvalidateOrg() {
  const qc = useQueryClient()
  return () => Promise.all([
    qc.invalidateQueries({ queryKey: ['employees'] }),
    qc.invalidateQueries({ queryKey: ['departments'] }),
    qc.invalidateQueries({ queryKey: ['teams'] }),
    qc.invalidateQueries({ queryKey: ['company'] }),
  ])
}

export function useChangeRole() {
  const invalidate = useInvalidateOrg()
  return useMutation({ mutationFn: (v: { id: number; role: Role }) => org.changeRole(v.id, v.role), onSuccess: invalidate })
}
export function useSetBlocked() {
  const invalidate = useInvalidateOrg()
  return useMutation({ mutationFn: (v: { id: number; blocked: boolean }) => org.setBlocked(v.id, v.blocked), onSuccess: invalidate })
}
export function useDismiss() {
  const invalidate = useInvalidateOrg()
  return useMutation({ mutationFn: (id: number) => org.dismissEmployee(id), onSuccess: invalidate })
}
