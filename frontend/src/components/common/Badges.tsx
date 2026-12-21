import type { AuditAction, Confidentiality, DeliveryStatus, Role } from '@/api/types'
import { AUDIT_LABELS, CONFIDENTIALITY_LABELS, ROLE_LABELS, STATUS_LABELS } from '@/lib/constants'
import { cn } from '@/lib/utils'

function Pill({ className, children }: { className: string; children: React.ReactNode }) {
  return <span className={cn('inline-flex items-center gap-1.5 whitespace-nowrap rounded-full px-2 py-0.5 text-xs font-medium', className)}>{children}</span>
}

const STATUS_STYLE: Record<DeliveryStatus, { pill: string; dot: string }> = {
  Sent: { pill: 'bg-indigo-50 text-indigo-700', dot: 'bg-indigo-500' },
  Viewed: { pill: 'bg-sky-50 text-sky-700', dot: 'bg-sky-500' },
  Acknowledged: { pill: 'bg-emerald-50 text-emerald-700', dot: 'bg-emerald-500' },
  Revoked: { pill: 'bg-rose-50 text-rose-700', dot: 'bg-rose-500' },
}

export function StatusBadge({ status }: { status: DeliveryStatus }) {
  const s = STATUS_STYLE[status]
  return <Pill className={s.pill}><span className={cn('size-1.5 rounded-full', s.dot)} />{STATUS_LABELS[status]}</Pill>
}

const CONF_STYLE: Record<Confidentiality, string> = {
  Internal: 'bg-slate-100 text-slate-700',
  Confidential: 'bg-amber-50 text-amber-800',
  HighlyConfidential: 'bg-red-50 text-red-700',
}
export function ConfidentialityBadge({ level }: { level: Confidentiality }) {
  return <Pill className={CONF_STYLE[level]}>{CONFIDENTIALITY_LABELS[level]}</Pill>
}

export function RoleBadge({ role }: { role: Role }) {
  return <Pill className="bg-violet-50 text-violet-700">{ROLE_LABELS[role]}</Pill>
}

const ACTION_STYLE: Partial<Record<AuditAction, string>> = {
  AccessRevoked: 'bg-rose-50 text-rose-700', DocumentDeleted: 'bg-rose-50 text-rose-700',
  DocumentAcknowledged: 'bg-emerald-50 text-emerald-700', DocumentDownloaded: 'bg-amber-50 text-amber-800',
  DocumentViewed: 'bg-sky-50 text-sky-700',
}
export function ActionBadge({ action }: { action: AuditAction }) {
  return <Pill className={ACTION_STYLE[action] ?? 'bg-slate-100 text-slate-700'}>{AUDIT_LABELS[action]}</Pill>
}
