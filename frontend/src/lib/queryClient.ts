import { MutationCache, QueryCache, QueryClient } from '@tanstack/react-query'
import { toast } from 'sonner'
import { ApiError, describeError } from '@/api/errors'

declare module '@tanstack/react-query' {
  interface Register {
    // silent: true отключает общее уведомление об ошибке (страница сама показывает состояние ошибки)
    queryMeta: { silent?: boolean }
    mutationMeta: { silent?: boolean }
  }
}

/** Централизованная обработка ошибок: 401 обрабатывает сессия, остальное показывается уведомлением. */
export function notifyError(error: unknown, opts: { query?: boolean } = {}) {
  if (!(error instanceof ApiError)) { toast.error('Неожиданная ошибка'); return }
  switch (error.status) {
    case 401: return // сессия закрыта, интерфейс сам вернёт на страницу входа
    case 403: toast.error('Недостаточно прав', { description: error.message }); return
    case 404: if (!opts.query) toast.error('Не найдено', { description: error.message }); return
    case 429: toast.warning('Слишком много запросов', { description: 'Подождите около минуты и повторите попытку.' }); return
    case 0: toast.error('Нет связи с сервером', { description: error.message }); return
    default:
      toast.error(error.status >= 500 ? 'Ошибка сервера' : 'Не удалось выполнить действие', {
        description: describeError(error) + (error.correlationId ? ` (код ${error.correlationId.slice(0, 8)})` : ''),
      })
  }
}

export const queryClient = new QueryClient({
  queryCache: new QueryCache({
    onError: (error, query) => { if (!query.meta?.silent) notifyError(error, { query: true }) },
  }),
  mutationCache: new MutationCache({
    onError: (error, _v, _c, mutation) => { if (!mutation.meta?.silent) notifyError(error) },
  }),
  defaultOptions: {
    queries: {
      staleTime: 15_000,
      refetchOnWindowFocus: false,
      // Ошибки 4xx повторять бессмысленно; сетевые сбои и 5xx пробуем один раз ещё.
      retry: (count, error) => !(error instanceof ApiError && error.status !== 0 && error.status < 500) && count < 1,
    },
  },
})
