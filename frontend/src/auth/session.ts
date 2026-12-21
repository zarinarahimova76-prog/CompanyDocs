import axios from 'axios'
import type { AuthResponse, User } from '@/api/types'

/**
 * Хранение сессии.
 *  - access-токен живёт только в памяти (15 минут) и не попадает в хранилище браузера;
 *  - refresh-токен лежит в sessionStorage: он переживает перезагрузку вкладки, но не делится между вкладками.
 *    Это важно: бэкенд ротирует refresh-токены и считает повторное использование старого токена кражей,
 *    поэтому две вкладки с одним токеном закрыли бы друг другу сессию.
 *  Компромисс: токен в sessionStorage доступен скрипту страницы (риск XSS). Сервер не выдаёт HttpOnly-cookie,
 *    поэтому это лучший вариант без изменения протокола. На страницах нет сторонних скриптов и нет dangerouslySetInnerHTML.
 */
const REFRESH_KEY = 'companydocs.refresh'
const API_BASE = import.meta.env.VITE_API_BASE_URL ?? '/api'

let accessToken: string | null = null
let inflight: Promise<AuthResponse> | null = null
const expireListeners = new Set<() => void>()

export const session = {
  get accessToken() { return accessToken },
  get hasRefreshToken() { return !!sessionStorage.getItem(REFRESH_KEY) },

  set(auth: AuthResponse) {
    accessToken = auth.accessToken
    sessionStorage.setItem(REFRESH_KEY, auth.refreshToken)
  },

  clear() {
    accessToken = null
    sessionStorage.removeItem(REFRESH_KEY)
  },

  get refreshToken() { return sessionStorage.getItem(REFRESH_KEY) },

  /** Вызывается, когда обновить сессию не удалось: интерфейс должен вернуть пользователя на страницу входа. */
  onExpire(listener: () => void) {
    expireListeners.add(listener)
    return () => { expireListeners.delete(listener) }
  },

  expire() {
    this.clear()
    expireListeners.forEach((l) => l())
  },

  /**
   * Обновление токенов. Все параллельные вызовы делят один запрос: ротация на сервере одноразовая,
   * второй запрос с тем же токеном был бы воспринят как кража и закрыл бы сессию.
   */
  refresh(): Promise<AuthResponse> {
    const token = sessionStorage.getItem(REFRESH_KEY)
    if (!token) return Promise.reject(new Error('no refresh token'))
    inflight ??= axios
      .post<AuthResponse>(`${API_BASE}/auth/refresh`, { refreshToken: token })
      .then((r) => { session.set(r.data); return r.data })
      .finally(() => { inflight = null })
    return inflight
  },
}

export type { User }
