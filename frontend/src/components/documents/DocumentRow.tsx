import { Link } from 'react-router-dom'
import { Eye, FileSpreadsheet, FileText, Image as ImageIcon, Presentation, Users } from 'lucide-react'
import type { DocumentSummary } from '@/api/types'
import { ConfidentialityBadge, StatusBadge } from '@/components/common/Badges'
import { CATEGORY_LABELS, DISTRIBUTION_LABELS } from '@/lib/constants'
import { fileExtension, formatBytes, formatRelative } from '@/lib/format'
import { cn } from '@/lib/utils'

export function FileIcon({ name, className }: { name: string; className?: string }) {
  const ext = fileExtension(name)
  const Icon = ['png', 'jpg', 'jpeg'].includes(ext) ? ImageIcon
    : ['xls', 'xlsx', 'ods', 'csv'].includes(ext) ? FileSpreadsheet
    : ['ppt', 'pptx'].includes(ext) ? Presentation : FileText
  const color = ext === 'pdf' ? 'bg-rose-50 text-rose-600' : ['doc', 'docx', 'odt'].includes(ext) ? 'bg-sky-50 text-sky-600'
    : ['xls', 'xlsx', 'ods', 'csv'].includes(ext) ? 'bg-emerald-50 text-emerald-600' : ['ppt', 'pptx'].includes(ext) ? 'bg-orange-50 text-orange-600' : 'bg-slate-100 text-slate-600'
  return <span className={cn('flex size-10 shrink-0 items-center justify-center rounded-lg', color, className)}><Icon className="size-5" /></span>
}

/** Строка списка документов: одинаково хорошо выглядит на телефоне и на широком экране. */
export function DocumentRow({ doc, mode }: { doc: DocumentSummary; mode: 'received' | 'sent' }) {
  const unread = mode === 'received' && doc.myStatus === 'Sent'
  return (
    <Link to={`/documents/${doc.id}`} className="group flex items-center gap-4 px-4 py-3.5 transition-colors hover:bg-muted/50 focus-visible:bg-muted/50 focus-visible:outline-none">
      <FileIcon name={doc.fileName} />
      <div className="min-w-0 flex-1">
        <div className="flex items-center gap-2">
          {unread && <span className="size-2 shrink-0 rounded-full bg-primary" aria-label="Не прочитано" />}
          <p className={cn('truncate text-sm', unread ? 'font-semibold' : 'font-medium')}>{doc.title}</p>
        </div>
        <p className="mt-0.5 truncate text-xs text-muted-foreground">
          {mode === 'received' ? doc.sender.fullName : DISTRIBUTION_LABELS[doc.distribution]} · {CATEGORY_LABELS[doc.category]} · {formatBytes(doc.sizeBytes)}
        </p>
        <div className="mt-2 flex flex-wrap items-center gap-1.5 sm:hidden">
          <ConfidentialityBadge level={doc.confidentiality} />
          {mode === 'received' && doc.myStatus && <StatusBadge status={doc.myStatus} />}
        </div>
      </div>
      <div className="hidden shrink-0 items-center gap-2 sm:flex">
        <ConfidentialityBadge level={doc.confidentiality} />
        {mode === 'received' && doc.myStatus && <StatusBadge status={doc.myStatus} />}
        {mode === 'sent' && (
          <span className="inline-flex items-center gap-3 text-xs text-muted-foreground">
            <span className="inline-flex items-center gap-1" title="Получателей"><Users className="size-3.5" />{doc.recipientCount ?? 0}</span>
            <span className="inline-flex items-center gap-1" title="Просмотрели"><Eye className="size-3.5" />{doc.viewedCount ?? 0}</span>
          </span>
        )}
      </div>
      <time className="w-24 shrink-0 text-right text-xs text-muted-foreground" dateTime={doc.sentAt}>{formatRelative(doc.sentAt)}</time>
    </Link>
  )
}
