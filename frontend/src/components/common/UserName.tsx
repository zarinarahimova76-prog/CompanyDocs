import { useEmployee } from '@/hooks/queries'
import { Skeleton } from '@/components/ui/skeleton'

/** Имя сотрудника по id (кэшируется): для руководителей отделов и команд. */
export function UserName({ id, fallback = 'Не назначен' }: { id: number | null | undefined; fallback?: string }) {
  const { data, isLoading, isError } = useEmployee(id)
  if (!id) return <span className="text-muted-foreground">{fallback}</span>
  if (isLoading) return <Skeleton className="inline-block h-4 w-28 align-middle" />
  if (isError || !data) return <span className="text-muted-foreground">Сотрудник #{id}</span>
  return <>{data.fullName}</>
}
