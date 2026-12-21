import { Link } from 'react-router-dom'
import { Inbox, Send, SearchX, Upload } from 'lucide-react'
import type { Confidentiality, DeliveryStatus, DocumentCategory } from '@/api/types'
import { Button } from '@/components/ui/button'
import { Card } from '@/components/ui/card'
import { NativeSelect } from '@/components/ui/native-select'
import { EmptyState, ErrorState, ListSkeleton } from '@/components/common/States'
import { PageHeader } from '@/components/common/PageHeader'
import { Pagination } from '@/components/common/Pagination'
import { SearchInput } from '@/components/common/SearchInput'
import { DocumentRow } from '@/components/documents/DocumentRow'
import { useReceived, useSent } from '@/hooks/queries'
import { useUrlState } from '@/hooks/useUrlState'
import { CATEGORY_LABELS, CONFIDENTIALITY_LABELS, STATUS_LABELS } from '@/lib/constants'
import { dayEndIso, dayStartIso } from '@/lib/format'
import { Input } from '@/components/ui/input'

const KEYS = ['search', 'category', 'confidentiality', 'status', 'sortBy', 'desc', 'from', 'to', 'page'] as const
const STATUSES: DeliveryStatus[] = ['Sent', 'Viewed', 'Acknowledged', 'Revoked']

export function DocumentsListPage({ mode }: { mode: 'received' | 'sent' }) {
  const [f, setF] = useUrlState(KEYS)
  const params = {
    search: f.search || undefined,
    category: (f.category || undefined) as DocumentCategory | undefined,
    confidentiality: (f.confidentiality || undefined) as Confidentiality | undefined,
    status: mode === 'received' ? ((f.status || undefined) as DeliveryStatus | undefined) : undefined,
    sortBy: f.sortBy || undefined,
    desc: f.desc ? f.desc === 'true' : undefined,
    from: f.from ? dayStartIso(f.from) : undefined,
    to: f.to ? dayEndIso(f.to) : undefined,
    page: f.page ? Number(f.page) : 1,
    pageSize: 15,
  }
  // Оба хука вызываются всегда (правила хуков), но запрос уходит только для нужного режима.
  const received = useReceived(params, mode === 'received')
  const sent = useSent(params, mode === 'sent')
  const q = mode === 'received' ? received : sent
  const filtered = !!(f.search || f.category || f.confidentiality || f.status || f.from || f.to)

  const sortValue = `${f.sortBy || 'date'}:${f.desc === 'false' ? 'asc' : 'desc'}`
  function setSort(v: string) {
    const [by, dir] = v.split(':')
    setF({ sortBy: by === 'date' ? null : by, desc: dir === 'asc' ? 'false' : null })
  }

  return (
    <>
      <PageHeader
        title={mode === 'received' ? 'Входящие' : 'Отправленные'}
        description={mode === 'received' ? 'Документы, которые отправили вам.' : 'Документы, которые вы отправили, и статусы получателей.'}
        actions={<Link to="/documents/new"><Button><Upload /> Отправить документ</Button></Link>}
      />
      <Card className="gap-0 overflow-hidden p-0">
        <div className="flex flex-col gap-2 border-b p-3 lg:flex-row lg:items-center">
          <div className="lg:w-72"><SearchInput value={f.search} onChange={(v) => setF({ search: v })} placeholder="Поиск по названию" /></div>
          <div className="grid flex-1 grid-cols-2 gap-2 lg:flex lg:flex-wrap lg:justify-end">
            {mode === 'received' && (
              <NativeSelect className="h-9 lg:w-40" aria-label="Статус" value={f.status} onChange={(e) => setF({ status: e.target.value })}>
                <option value="">Все статусы</option>
                {STATUSES.map((s) => <option key={s} value={s}>{STATUS_LABELS[s]}</option>)}
              </NativeSelect>
            )}
            <NativeSelect className="h-9 lg:w-40" aria-label="Категория" value={f.category} onChange={(e) => setF({ category: e.target.value })}>
              <option value="">Все категории</option>
              {(Object.keys(CATEGORY_LABELS) as DocumentCategory[]).map((c) => <option key={c} value={c}>{CATEGORY_LABELS[c]}</option>)}
            </NativeSelect>
            <NativeSelect className="h-9 lg:w-44" aria-label="Конфиденциальность" value={f.confidentiality} onChange={(e) => setF({ confidentiality: e.target.value })}>
              <option value="">Любая конфиденциальность</option>
              {(Object.keys(CONFIDENTIALITY_LABELS) as Confidentiality[]).map((c) => <option key={c} value={c}>{CONFIDENTIALITY_LABELS[c]}</option>)}
            </NativeSelect>
            <Input type="date" className="h-9 lg:w-36" aria-label="Дата с" value={f.from} max={f.to || undefined} onChange={(e) => setF({ from: e.target.value })} />
            <Input type="date" className="h-9 lg:w-36" aria-label="Дата по" value={f.to} min={f.from || undefined} onChange={(e) => setF({ to: e.target.value })} />
            <NativeSelect className="h-9 lg:w-44" aria-label="Сортировка" value={sortValue} onChange={(e) => setSort(e.target.value)}>
              <option value="date:desc">Сначала новые</option>
              <option value="date:asc">Сначала старые</option>
              <option value="title:asc">По названию А–Я</option>
              <option value="title:desc">По названию Я–А</option>
              <option value="category:asc">По категории</option>
            </NativeSelect>
          </div>
        </div>

        {q.isLoading ? <ListSkeleton />
          : q.isError ? <ErrorState error={q.error} onRetry={() => q.refetch()} />
          : q.data && q.data.items.length === 0 ? (
            filtered ? (
              <EmptyState icon={<SearchX className="size-6" />} title="Ничего не найдено" description="Измените или сбросьте фильтры."
                action={<Button variant="outline" onClick={() => setF({ search: null, category: null, confidentiality: null, status: null, from: null, to: null })}>Сбросить фильтры</Button>} />
            ) : mode === 'received' ? (
              <EmptyState icon={<Inbox className="size-6" />} title="Входящих документов пока нет" description="Когда коллеги отправят вам документ, он появится здесь." />
            ) : (
              <EmptyState icon={<Send className="size-6" />} title="Вы ещё ничего не отправляли" description="Загрузите файл и выберите получателей."
                action={<Link to="/documents/new"><Button>Отправить документ</Button></Link>} />
            )
          ) : q.data ? (
            <div className={q.isFetching ? 'opacity-60 transition-opacity' : 'transition-opacity'}>
              <div className="divide-y">{q.data.items.map((d) => <DocumentRow key={d.id} doc={d} mode={mode} />)}</div>
              <Pagination data={q.data} onPage={(page) => setF({ page }, { keepPage: true })} />
            </div>
          ) : null}
      </Card>
    </>
  )
}
