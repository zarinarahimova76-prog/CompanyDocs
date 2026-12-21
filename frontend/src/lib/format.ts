import { format, formatDistanceToNow, isValid, parseISO } from 'date-fns'
import { ru } from 'date-fns/locale'

function toDate(value: string | Date): Date {
  // Сервер отдаёт UTC; если суффикса зоны нет, считаем время UTC.
  if (value instanceof Date) return value
  return parseISO(/[zZ]|[+-]\d\d:?\d\d$/.test(value) ? value : value + 'Z')
}

export function formatDate(value: string | null | undefined): string {
  if (!value) return '—'
  const d = toDate(value)
  return isValid(d) ? format(d, 'd MMM yyyy', { locale: ru }) : '—'
}

export function formatDateTime(value: string | null | undefined): string {
  if (!value) return '—'
  const d = toDate(value)
  return isValid(d) ? format(d, 'd MMM yyyy, HH:mm', { locale: ru }) : '—'
}

export function formatRelative(value: string | null | undefined): string {
  if (!value) return '—'
  const d = toDate(value)
  return isValid(d) ? formatDistanceToNow(d, { addSuffix: true, locale: ru }) : '—'
}

export function formatBytes(bytes: number): string {
  if (bytes < 1024) return `${bytes} Б`
  if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(1)} КБ`
  return `${(bytes / 1024 / 1024).toFixed(1)} МБ`
}

export function initials(name: string): string {
  return name.split(/\s+/).filter(Boolean).slice(0, 2).map((p) => p[0]!.toUpperCase()).join('')
}

export function fileExtension(name: string): string {
  const i = name.lastIndexOf('.')
  return i < 0 ? '' : name.slice(i + 1).toLowerCase()
}

/** Начало и конец локального дня в ISO (UTC) для фильтров «с / по». */
export function dayStartIso(date: string): string { return new Date(`${date}T00:00:00`).toISOString() }
export function dayEndIso(date: string): string { return new Date(`${date}T23:59:59.999`).toISOString() }
