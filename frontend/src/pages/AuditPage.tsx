import { Link } from 'react-router-dom'
import { ScrollText, SearchX } from 'lucide-react'
import type { AuditAction } from '@/api/types'
import { Button } from '@/components/ui/button'
import { Card } from '@/components/ui/card'
import { Input } from '@/components/ui/input'
import { NativeSelect } from '@/components/ui/native-select'
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '@/components/ui/table'
import { ActionBadge } from '@/components/common/Badges'
import { EmptyState, ErrorState, ListSkeleton } from '@/components/common/States'
import { PageHeader } from '@/components/common/PageHeader'
import { Pagination } from '@/components/common/Pagination'
import { SearchInput } from '@/components/common/SearchInput'
import { RequireAccess } from '@/auth/ProtectedRoute'
import { can } from '@/auth/permissions'
import { useAudit } from '@/hooks/queries'
import { useUrlState } from '@/hooks/useUrlState'
import { AUDIT_LABELS } from '@/lib/constants'
import { dayEndIso, dayStartIso, formatDateTime } from '@/lib/format'

const KEYS = ['search', 'action', 'from', 'to', 'documentId', 'page'] as const

export function AuditPage() {
  return <RequireAccess allow={can.useDocuments}><Audit /></RequireAccess>
}

function Audit() {
  const [f, setF] = useUrlState(KEYS)
  const q = useAudit({
    search: f.search || undefined, action: (f.action || undefined) as AuditAction | undefined,
    documentId: f.documentId ? Number(f.documentId) : undefined,
    from: f.from ? dayStartIso(f.from) : undefined, to: f.to ? dayEndIso(f.to) : undefined,
    page: f.page ? Number(f.page) : 1, pageSize: 25,
  })
  const filtered = !!(f.search || f.action || f.from || f.to || f.documentId)

  return (
    <>
      <PageHeader title="Журнал действий" description="Кто и когда открывал, скачивал и подтверждал документы, которые вы отправили, и кому вы меняли доступ." />
      <Card className="gap-0 overflow-hidden p-0">
        <div className="grid gap-2 border-b p-3 sm:grid-cols-2 lg:flex lg:flex-wrap lg:items-center">
          <div className="lg:w-72"><SearchInput value={f.search} onChange={(v) => setF({ search: v })} placeholder="Документ или сотрудник" /></div>
          <NativeSelect className="h-9 lg:w-56" aria-label="Действие" value={f.action} onChange={(e) => setF({ action: e.target.value })}>
            <option value="">Все действия</option>
            {(Object.keys(AUDIT_LABELS) as AuditAction[]).map((a) => <option key={a} value={a}>{AUDIT_LABELS[a]}</option>)}
          </NativeSelect>
          <Input type="date" className="h-9 lg:w-36" aria-label="Дата с" value={f.from} max={f.to || undefined} onChange={(e) => setF({ from: e.target.value })} />
          <Input type="date" className="h-9 lg:w-36" aria-label="Дата по" value={f.to} min={f.from || undefined} onChange={(e) => setF({ to: e.target.value })} />
          {f.documentId && <Button variant="outline" size="sm" onClick={() => setF({ documentId: null })}>Документ №{f.documentId} ✕</Button>}
        </div>
        {q.isLoading ? <ListSkeleton />
          : q.isError ? <ErrorState error={q.error} onRetry={() => q.refetch()} />
          : q.data!.items.length === 0 ? (
            filtered ? <EmptyState icon={<SearchX className="size-6" />} title="Событий не найдено" description="Измените или сбросьте фильтры."
                action={<Button variant="outline" onClick={() => setF({ search: null, action: null, from: null, to: null, documentId: null })}>Сбросить фильтры</Button>} />
              : <EmptyState icon={<ScrollText className="size-6" />} title="Журнал пуст" description="Здесь появятся действия по документам, которые вы отправили." />
          ) : (
            <div className={q.isFetching ? 'opacity-60 transition-opacity' : 'transition-opacity'}>
              <Table>
                <TableHeader><TableRow>
                  <TableHead>Время</TableHead><TableHead>Действие</TableHead><TableHead>Кто</TableHead><TableHead className="hidden xl:table-cell">Кому</TableHead><TableHead>Документ</TableHead>
                </TableRow></TableHeader>
                <TableBody>
                  {q.data!.items.map((e) => (
                    <TableRow key={e.id}>
                      <TableCell className="whitespace-nowrap text-xs text-muted-foreground">{formatDateTime(e.occurredAt)}</TableCell>
                      <TableCell><ActionBadge action={e.action} /></TableCell>
                      <TableCell className="text-sm"><span className="font-medium">{e.actorName}</span>{e.targetName && <span className="block text-xs text-muted-foreground xl:hidden">→ {e.targetName}</span>}</TableCell>
                      <TableCell className="hidden text-sm xl:table-cell">{e.targetName ?? '—'}</TableCell>
                      <TableCell className="max-w-56"><Link to={`/documents/${e.documentId}`} className="block truncate text-sm text-primary hover:underline">{e.documentTitle}</Link></TableCell>
                    </TableRow>
                  ))}
                </TableBody>
              </Table>
              <Pagination data={q.data!} onPage={(page) => setF({ page }, { keepPage: true })} />
            </div>
          )}
      </Card>
    </>
  )
}
