import { http, fileNameFromDisposition } from './client'
import type {
  AuditEntry, AuditLog, AuditParams, Comment, DocumentDetails, DocumentListParams, DocumentSummary, Paged,
  Recipient, RecipientSelection, Confidentiality, DocumentCategory,
} from './types'

export const listReceived = async (params: DocumentListParams) => (await http.get<Paged<DocumentSummary>>('/documents/received', { params })).data
export const listSent = async (params: DocumentListParams) => (await http.get<Paged<DocumentSummary>>('/documents/sent', { params })).data
export const getDocument = async (id: number) => (await http.get<DocumentDetails>(`/documents/${id}`)).data
export const getHistory = async (id: number, params: { page?: number; pageSize?: number }) =>
  (await http.get<Paged<AuditLog>>(`/documents/${id}/history`, { params })).data
export const listAudit = async (params: AuditParams) => (await http.get<Paged<AuditEntry>>('/audit', { params })).data
export const getComments = async (id: number) => (await http.get<Comment[]>(`/documents/${id}/comments`)).data
export const addComment = async (id: number, text: string) => (await http.post<Comment>(`/documents/${id}/comments`, { text })).data
export const acknowledge = async (id: number) => { await http.post(`/documents/${id}/acknowledge`) }
export const deleteDocument = async (id: number) => { await http.delete(`/documents/${id}`) }
export const revokeRecipient = async (id: number, userId: number) => { await http.delete(`/documents/${id}/recipients/${userId}`) }
export const addRecipients = async (id: number, selection: RecipientSelection) =>
  (await http.post<Recipient[]>(`/documents/${id}/recipients`, selection)).data

export interface UploadInput {
  file: File
  title: string
  description?: string
  category: DocumentCategory
  confidentiality: Confidentiality
  selection: RecipientSelection
}

/** Загрузка multipart/form-data; имена полей совпадают с UploadDocumentForm бэкенда. */
export async function uploadDocument(input: UploadInput, onProgress: (percent: number) => void): Promise<DocumentDetails> {
  const form = new FormData()
  form.append('File', input.file, input.file.name)
  form.append('Title', input.title)
  if (input.description) form.append('Description', input.description)
  form.append('Category', input.category)
  form.append('Confidentiality', input.confidentiality)
  form.append('Distribution', input.selection.distribution)
  input.selection.userIds.forEach((id) => form.append('UserIds', String(id)))
  input.selection.roles.forEach((r) => form.append('Roles', r))
  if (input.selection.departmentId != null) form.append('DepartmentId', String(input.selection.departmentId))
  if (input.selection.teamId != null) form.append('TeamId', String(input.selection.teamId))
  const res = await http.post<DocumentDetails>('/documents', form, {
    onUploadProgress: (e) => { if (e.total) onProgress(Math.round((e.loaded / e.total) * 100)) },
  })
  return res.data
}

/** Скачивание всегда идёт через API с токеном: публичных ссылок на файлы нет, доступ проверяет сервер. */
export async function fetchDocumentFile(id: number, fallbackName: string): Promise<{ blob: Blob; fileName: string }> {
  const res = await http.get<Blob>(`/documents/${id}/download`, { responseType: 'blob' })
  return { blob: res.data, fileName: fileNameFromDisposition(res.headers['content-disposition'] as string | undefined, fallbackName) }
}

export function saveBlob(blob: Blob, fileName: string) {
  const url = URL.createObjectURL(blob)
  const a = document.createElement('a')
  a.href = url
  a.download = fileName
  document.body.appendChild(a)
  a.click()
  a.remove()
  setTimeout(() => URL.revokeObjectURL(url), 10_000)
}
