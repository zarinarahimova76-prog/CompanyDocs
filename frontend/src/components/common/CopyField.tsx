import { Check, Copy } from 'lucide-react'
import { useState } from 'react'
import { toast } from 'sonner'
import { Button } from '@/components/ui/button'

export function CopyField({ value, label }: { value: string; label: string }) {
  const [copied, setCopied] = useState(false)
  async function copy() {
    try {
      await navigator.clipboard.writeText(value)
      setCopied(true)
      toast.success('Скопировано')
      setTimeout(() => setCopied(false), 2000)
    } catch {
      toast.error('Не удалось скопировать', { description: 'Выделите текст и скопируйте вручную.' })
    }
  }
  return (
    <div>
      <p className="mb-1 text-xs font-medium text-muted-foreground">{label}</p>
      <div className="flex items-center gap-2">
        <code className="min-w-0 flex-1 break-all rounded-md border bg-muted px-2.5 py-1.5 text-xs select-all">{value}</code>
        <Button type="button" variant="outline" size="icon" onClick={copy} aria-label={`Копировать: ${label}`}>
          {copied ? <Check /> : <Copy />}
        </Button>
      </div>
    </div>
  )
}
