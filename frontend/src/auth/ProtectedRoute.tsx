import { Navigate, Outlet, useLocation } from 'react-router-dom'
import { Loader2, Lock } from 'lucide-react'
import type { User } from '@/api/types'
import { EmptyState } from '@/components/common/States'
import { useAuth } from './AuthContext'

export function FullPageLoader() {
  return (
    <div className="flex min-h-svh items-center justify-center text-muted-foreground" role="status" aria-label="Загрузка">
      <Loader2 className="size-6 animate-spin" />
    </div>
  )
}

/** Закрывает приватные страницы: без сессии отправляет на вход и запоминает, куда вернуться. */
export function ProtectedRoute() {
  const { status } = useAuth()
  const location = useLocation()
  if (status === 'loading') return <FullPageLoader />
  if (status === 'anonymous') return <Navigate to="/login" replace state={{ from: location.pathname + location.search }} />
  return <Outlet />
}

/** Защита раздела по правилу из permissions.ts. Это удобство интерфейса: настоящую проверку делает сервер. */
export function RequireAccess({ allow, children }: { allow: (u: User) => boolean; children: React.ReactNode }) {
  const { user } = useAuth()
  if (!user) return null
  if (!allow(user)) {
    return <EmptyState icon={<Lock className="size-6" />} title="Раздел недоступен" description="Для вашей роли этот раздел не предусмотрен." className="py-24" />
  }
  return <>{children}</>
}
