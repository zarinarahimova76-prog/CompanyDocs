import { useCallback, useMemo } from 'react'
import { useSearchParams } from 'react-router-dom'

/**
 * Состояние фильтров списка хранится в адресной строке: страницу можно обновить, отправить ссылкой,
 * а кнопка «назад» возвращает к прежним фильтрам.
 */
export function useUrlState<K extends string>(keys: readonly K[]) {
  const [params, setParams] = useSearchParams()
  const values = useMemo(() => {
    const out = {} as Record<K, string>
    for (const k of keys) out[k] = params.get(k) ?? ''
    return out
  }, [params, keys])

  const set = useCallback((patch: Partial<Record<K, string | number | null>>, opts: { keepPage?: boolean } = {}) => {
    setParams((prev) => {
      const next = new URLSearchParams(prev)
      for (const [k, v] of Object.entries(patch) as [string, string | number | null][]) {
        if (v === null || v === '' || v === undefined) next.delete(k)
        else next.set(k, String(v))
      }
      if (!opts.keepPage && !('page' in patch)) next.delete('page') // смена фильтра сбрасывает страницу
      return next
    }, { replace: true })
  }, [setParams])

  return [values, set] as const
}
