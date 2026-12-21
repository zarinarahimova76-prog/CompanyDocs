import { createContext, useCallback, useContext, useEffect, useMemo, useState, type ReactNode } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import * as authApi from '@/api/auth'
import type { User } from '@/api/types'
import { session } from './session'

type Status = 'loading' | 'authenticated' | 'anonymous'

interface AuthContextValue {
  status: Status
  user: User | null
  /** true, если сессия закончилась сама (токен истёк или отозван), а не по кнопке «Выйти». */
  expired: boolean
  login(email: string, password: string): Promise<User>
  logout(): Promise<void>
  reloadUser(): Promise<void>
}

const AuthContext = createContext<AuthContextValue | null>(null)

// Восстановление сессии вызывается один раз на загрузку страницы (в StrictMode эффект запускается дважды;
// общий промис не даёт отправить refresh-токен дважды: повтор был бы расценён сервером как кража токена).
let bootstrap: Promise<User | null> | null = null
function restoreSession(): Promise<User | null> {
  bootstrap ??= session.hasRefreshToken
    ? session.refresh().then((r) => r.user).catch(() => { session.clear(); return null })
    : Promise.resolve(null)
  return bootstrap
}

export function AuthProvider({ children }: { children: ReactNode }) {
  const queryClient = useQueryClient()
  const [status, setStatus] = useState<Status>('loading')
  const [user, setUser] = useState<User | null>(null)
  const [expired, setExpired] = useState(false)

  useEffect(() => {
    let alive = true
    restoreSession().then((u) => {
      if (!alive) return
      setUser(u)
      setStatus(u ? 'authenticated' : 'anonymous')
    })
    return () => { alive = false }
  }, [])

  useEffect(() => session.onExpire(() => {
    queryClient.clear()
    setUser(null)
    setExpired(true)
    setStatus('anonymous')
  }), [queryClient])

  const login = useCallback(async (email: string, password: string) => {
    const result = await authApi.login(email, password)
    session.set(result)
    queryClient.clear()
    setUser(result.user)
    setExpired(false)
    setStatus('authenticated')
    return result.user
  }, [queryClient])

  const logout = useCallback(async () => {
    const token = session.refreshToken
    try { if (token) await authApi.logout(token) } catch { /* сессия всё равно закрывается локально */ }
    session.clear()
    queryClient.clear()
    setUser(null)
    setExpired(false)
    setStatus('anonymous')
  }, [queryClient])

  const reloadUser = useCallback(async () => { setUser(await authApi.me()) }, [])

  const value = useMemo(() => ({ status, user, expired, login, logout, reloadUser }), [status, user, expired, login, logout, reloadUser])
  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>
}

export function useAuth(): AuthContextValue {
  const ctx = useContext(AuthContext)
  if (!ctx) throw new Error('useAuth вне AuthProvider')
  return ctx
}

export function useCurrentUser(): User {
  const { user } = useAuth()
  if (!user) throw new Error('Пользователь не загружен')
  return user
}
