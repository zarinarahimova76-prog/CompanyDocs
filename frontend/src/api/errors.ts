import { AxiosError } from 'axios'

/** Единый вид ошибки API (ProblemDetails бэкенда + сетевые сбои). */
export class ApiError extends Error {
  readonly status: number
  readonly title: string
  readonly fieldErrors: Record<string, string[]>
  readonly correlationId?: string

  constructor(init: { status: number; title: string; detail?: string; fieldErrors?: Record<string, string[]>; correlationId?: string }) {
    super(init.detail || init.title)
    this.name = 'ApiError'
    this.status = init.status
    this.title = init.title
    this.fieldErrors = init.fieldErrors ?? {}
    this.correlationId = init.correlationId
  }

  get isNetwork() { return this.status === 0 }
}

interface ProblemBody { title?: string; detail?: string; status?: number; errors?: Record<string, string[]>; correlationId?: string }

async function readBody(data: unknown): Promise<ProblemBody | null> {
  try {
    if (data instanceof Blob) return data.size ? (JSON.parse(await data.text()) as ProblemBody) : null
    if (data && typeof data === 'object') return data as ProblemBody
  } catch { /* тело не JSON */ }
  return null
}

export async function toApiError(error: unknown): Promise<ApiError> {
  if (error instanceof ApiError) return error
  if (error instanceof AxiosError) {
    if (!error.response) {
      return new ApiError({ status: 0, title: 'Нет связи с сервером', detail: 'Не удалось связаться с сервером. Проверьте подключение и повторите попытку.' })
    }
    const body = await readBody(error.response.data)
    const status = error.response.status
    const fallback: Record<number, string> = {
      401: 'Требуется вход в систему.', 403: 'Недостаточно прав для этого действия.', 404: 'Не найдено.',
      413: 'Файл слишком большой.', 429: 'Слишком много запросов. Подождите минуту и повторите.',
    }
    return new ApiError({
      status,
      title: body?.title ?? 'Ошибка',
      detail: body?.detail ?? fallback[status] ?? (status >= 500 ? 'Внутренняя ошибка сервера.' : undefined),
      fieldErrors: body?.errors,
      correlationId: body?.correlationId ?? (error.response.headers?.['x-correlation-id'] as string | undefined),
    })
  }
  return new ApiError({ status: 0, title: 'Ошибка', detail: error instanceof Error ? error.message : 'Неизвестная ошибка' })
}

/** Текст для пользователя: сообщение сервера + первая ошибка полей. */
export function describeError(err: ApiError): string {
  const first = Object.values(err.fieldErrors)[0]?.[0]
  const base = err.message
  return first && !base.includes(first) ? `${base} ${first}` : base
}
