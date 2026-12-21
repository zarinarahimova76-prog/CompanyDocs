import { useRef, useState } from 'react'
import { FileUp, X } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { ALLOWED_EXTENSIONS, MAX_FILE_BYTES } from '@/lib/constants'
import { fileExtension, formatBytes } from '@/lib/format'
import { cn } from '@/lib/utils'
import { FileIcon } from './DocumentRow'

export function validateFile(file: File): string | null {
  if (!ALLOWED_EXTENSIONS.includes(fileExtension(file.name))) return `Недопустимый тип файла. Разрешены: ${ALLOWED_EXTENSIONS.join(', ')}.`
  if (file.size === 0) return 'Файл пустой.'
  if (file.size > MAX_FILE_BYTES) return `Файл больше ${formatBytes(MAX_FILE_BYTES)}.`
  return null
}

export function FileDropzone({ file, onChange, error, disabled }: {
  file: File | null; onChange: (f: File | null) => void; error?: string | null; disabled?: boolean
}) {
  const input = useRef<HTMLInputElement>(null)
  const [over, setOver] = useState(false)

  if (file) {
    return (
      <div className={cn('flex items-center gap-3 rounded-xl border bg-card p-3', error && 'border-destructive')}>
        <FileIcon name={file.name} />
        <div className="min-w-0 flex-1">
          <p className="truncate text-sm font-medium">{file.name}</p>
          <p className="text-xs text-muted-foreground">{formatBytes(file.size)}</p>
        </div>
        <Button type="button" variant="ghost" size="icon" disabled={disabled} onClick={() => onChange(null)} aria-label="Убрать файл"><X /></Button>
      </div>
    )
  }
  return (
    <div>
      <div
        role="button" tabIndex={0} aria-label="Выбрать файл или перетащить его сюда"
        onClick={() => input.current?.click()}
        onKeyDown={(e) => { if (e.key === 'Enter' || e.key === ' ') { e.preventDefault(); input.current?.click() } }}
        onDragOver={(e) => { e.preventDefault(); setOver(true) }}
        onDragLeave={() => setOver(false)}
        onDrop={(e) => { e.preventDefault(); setOver(false); const f = e.dataTransfer.files?.[0]; if (f) onChange(f) }}
        className={cn('flex cursor-pointer flex-col items-center gap-2 rounded-xl border-2 border-dashed px-6 py-10 text-center transition-colors',
          'hover:border-primary/60 hover:bg-accent/40 focus-visible:border-primary focus-visible:outline-none',
          over && 'border-primary bg-accent/60', error && 'border-destructive')}
      >
        <span className="flex size-11 items-center justify-center rounded-full bg-accent text-accent-foreground"><FileUp className="size-5" /></span>
        <p className="text-sm font-medium">Перетащите файл сюда или <span className="text-primary">выберите на компьютере</span></p>
        <p className="text-xs text-muted-foreground">PDF, Word, Excel, PowerPoint, изображения · до {formatBytes(MAX_FILE_BYTES)}</p>
        <input ref={input} type="file" className="hidden" accept={ALLOWED_EXTENSIONS.map((e) => `.${e}`).join(',')}
          onChange={(e) => { const f = e.target.files?.[0]; if (f) onChange(f); e.target.value = '' }} />
      </div>
    </div>
  )
}
