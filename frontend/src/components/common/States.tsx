import type { ReactNode } from 'react'
import { AlertTriangle, Inbox, Lock, SearchX, WifiOff } from 'lucide-react'
import { ApiError } from '@/api/errors'
import { Button } from '@/components/ui/button'
import { Skeleton } from '@/components/ui/skeleton'
import { cn } from '@/lib/utils'

export function EmptyState({ icon, title, description, action, className }: {
  icon?: ReactNode; title: string; description?: ReactNode; action?: ReactNode; className?: string
}) {
  return (
    <div className={cn('flex flex-col items-center justify-center gap-3 px-6 py-14 text-center', className)}>
      <div className="flex size-12 items-center justify-center rounded-full bg-muted text-muted-foreground">
        {icon ?? <Inbox className="size-6" />}
      </div>
      <div>
        <p className="font-medium">{title}</p>
        {description && <p className="mt-1 max-w-sm text-sm text-muted-foreground">{description}</p>}
      </div>
      {action}
    </div>
  )
}

/** Состояние ошибки: подбирает текст и иконку по коду ответа. 404 для чужого документа выглядит так же, как для несуществующего. */
export function ErrorState({ error, onRetry, className }: { error: unknown; onRetry?: () => void; className?: string }) {
  const api = error instanceof ApiError ? error : null
  const status = api?.status ?? 0
  const view =
    status === 404 ? { icon: <SearchX className="size-6" />, title: 'Не найдено', text: api?.message ?? 'Такого элемента нет или у вас нет к нему доступа.' }
    : status === 403 ? { icon: <Lock className="size-6" />, title: 'Недостаточно прав', text: api?.message ?? 'У вас нет прав для просмотра этого раздела.' }
    : status === 429 ? { icon: <AlertTriangle className="size-6" />, title: 'Слишком много запросов', text: 'Подождите около минуты и обновите страницу.' }
    : status === 0 ? { icon: <WifiOff className="size-6" />, title: 'Нет связи с сервером', text: api?.message ?? 'Проверьте подключение к сети.' }
    : { icon: <AlertTriangle className="size-6" />, title: 'Что-то пошло не так', text: api?.message ?? 'Не удалось загрузить данные.' }
  return (
    <EmptyState
      className={className}
      icon={view.icon}
      title={view.title}
      description={<>{view.text}{api?.correlationId && <span className="mt-1 block text-xs">Код: {api.correlationId.slice(0, 8)}</span>}</>}
      action={onRetry && status !== 404 && status !== 403 ? <Button variant="outline" onClick={onRetry}>Повторить</Button> : undefined}
    />
  )
}

export function ListSkeleton({ rows = 6 }: { rows?: number }) {
  return (
    <div className="divide-y">
      {Array.from({ length: rows }, (_, i) => (
        <div key={i} className="flex items-center gap-4 px-4 py-4">
          <Skeleton className="size-10 rounded-lg" />
          <div className="flex-1 space-y-2"><Skeleton className="h-4 w-1/2" /><Skeleton className="h-3 w-1/3" /></div>
          <Skeleton className="hidden h-6 w-24 sm:block" />
        </div>
      ))}
    </div>
  )
}
