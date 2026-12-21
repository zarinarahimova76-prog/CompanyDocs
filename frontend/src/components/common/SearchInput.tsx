import { useEffect, useState } from 'react'
import { Search, X } from 'lucide-react'
import { Input } from '@/components/ui/input'
import { useDebounce } from '@/hooks/useDebounce'

/** Поле поиска с задержкой: значение уходит в адресную строку (и запрос) через 350 мс после ввода. */
export function SearchInput({ value, onChange, placeholder = 'Поиск…' }: { value: string; onChange: (v: string) => void; placeholder?: string }) {
  const [text, setText] = useState(value)
  const debounced = useDebounce(text)
  useEffect(() => { setText(value) }, [value])
  useEffect(() => { if (debounced !== value) onChange(debounced) }, [debounced]) // eslint-disable-line react-hooks/exhaustive-deps
  return (
    <div className="relative">
      <Search className="pointer-events-none absolute top-1/2 left-2.5 size-4 -translate-y-1/2 text-muted-foreground" />
      <Input value={text} onChange={(e) => setText(e.target.value)} placeholder={placeholder} className="h-9 pr-8 pl-8" aria-label={placeholder} />
      {text && (
        <button type="button" onClick={() => { setText(''); onChange('') }} className="absolute top-1/2 right-2 -translate-y-1/2 text-muted-foreground hover:text-foreground" aria-label="Очистить поиск">
          <X className="size-4" />
        </button>
      )}
    </div>
  )
}
