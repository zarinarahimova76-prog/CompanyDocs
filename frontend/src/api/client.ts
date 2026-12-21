import axios, { type InternalAxiosRequestConfig } from 'axios'
import { session } from '@/auth/session'
import { toApiError } from './errors'

export const http = axios.create({
  baseURL: import.meta.env.VITE_API_BASE_URL ?? '/api',
  timeout: 120_000,
  headers: { Accept: 'application/json' },
})

type Retriable = InternalAxiosRequestConfig & { _retried?: boolean }

const isAuthCall = (url?: string) => !!url && /\/auth\/(login|refresh|accept-invitation)/.test(url)

http.interceptors.request.use((config) => {
  if (session.accessToken) config.headers.Authorization = `Bearer ${session.accessToken}`
  return config
})

http.interceptors.response.use(
  (response) => response,
  async (error) => {
    const config = error?.config as Retriable | undefined
    // 401: access-токен истёк или отозван. Один раз пробуем обновить сессию и повторить запрос.
    if (error?.response?.status === 401 && config && !config._retried && !isAuthCall(config.url) && session.hasRefreshToken) {
      config._retried = true
      try {
        await session.refresh()
        return http(config)
      } catch {
        session.expire()
      }
    } else if (error?.response?.status === 401 && !isAuthCall(config?.url)) {
      session.expire()
    }
    throw await toApiError(error)
  },
)

/** Достаёт имя файла из Content-Disposition (поддерживает filename*=UTF-8''...). */
export function fileNameFromDisposition(header: string | undefined, fallback: string): string {
  if (!header) return fallback
  const star = /filename\*=UTF-8''([^;]+)/i.exec(header)
  if (star?.[1]) { try { return decodeURIComponent(star[1]) } catch { /* ignore */ } }
  const plain = /filename="?([^";]+)"?/i.exec(header)
  return plain?.[1] ?? fallback
}
