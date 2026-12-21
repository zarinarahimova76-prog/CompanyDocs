import { ChevronLeft, ChevronRight } from 'lucide-react'
import { Button } from '@/components/ui/button'
import type { Paged } from '@/api/types'

export function Pagination({ data, onPage }: { data: Paged<unknown>; onPage: (page: number) => void }) {
  if (data.totalCount === 0) return null
  const from = (data.page - 1) * data.pageSize + 1
  const to = Math.min(data.page * data.pageSize, data.totalCount)
  return (
    <div className="flex items-center justify-between gap-3 border-t px-4 py-3 text-sm text-muted-foreground">
      <span>{from}–{to} из {data.totalCount}</span>
      <div className="flex items-center gap-1">
        <Button variant="outline" size="icon-sm" disabled={data.page <= 1} onClick={() => onPage(data.page - 1)} aria-label="Предыдущая страница">
          <ChevronLeft />
        </Button>
        <span className="min-w-16 text-center">{data.page} / {Math.max(1, data.totalPages)}</span>
        <Button variant="outline" size="icon-sm" disabled={data.page >= data.totalPages} onClick={() => onPage(data.page + 1)} aria-label="Следующая страница">
          <ChevronRight />
        </Button>
      </div>
    </div>
  )
}
