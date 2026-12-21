import { useEffect, useState } from 'react'
import { Download, Loader2 } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { Dialog, DialogContent, DialogDescription, DialogHeader, DialogTitle } from '@/components/ui/dialog'
import { EmptyState, ErrorState } from '@/components/common/States'
import { fetchDocumentFile, saveBlob } from '@/api/documents'
import type { DocumentDetails } from '@/api/types'

export const canPreview = (contentType: string) => contentType === 'application/pdf' || contentType.startsWith('image/')

/** Просмотр: файл запрашивается через API с токеном и показывается из памяти браузера (blob), публичной ссылки нет. */
export function FilePreview({ doc, open, onOpenChange }: { doc: DocumentDetails; open: boolean; onOpenChange: (o: boolean) => void }) {
  const [state, setState] = useState<{ url?: string; blob?: Blob; error?: unknown; loading: boolean }>({ loading: false })

  useEffect(() => {
    if (!open || !canPreview(doc.contentType)) return
    let url: string | undefined
    let alive = true
    setState({ loading: true })
    fetchDocumentFile(doc.id, doc.fileName)
      .then(({ blob }) => {
        if (!alive) return
        url = URL.createObjectURL(blob)
        setState({ url, blob, loading: false })
      })
      .catch((error) => { if (alive) setState({ error, loading: false }) })
    return () => { alive = false; if (url) URL.revokeObjectURL(url) }
  }, [open, doc.id, doc.fileName, doc.contentType])

  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      <DialogContent className="flex h-[88vh] max-w-5xl flex-col gap-3 sm:max-w-5xl">
        <DialogHeader>
          <DialogTitle className="truncate pr-8">{doc.fileName}</DialogTitle>
          <DialogDescription>Просмотр фиксируется в журнале как скачивание.</DialogDescription>
        </DialogHeader>
        <div className="min-h-0 flex-1 overflow-hidden rounded-lg border bg-muted/40">
          {!canPreview(doc.contentType) ? (
            <EmptyState title="Просмотр недоступен для этого типа файла" description="Скачайте файл и откройте его в подходящей программе." />
          ) : state.loading ? (
            <div className="flex h-full items-center justify-center text-muted-foreground"><Loader2 className="size-6 animate-spin" /></div>
          ) : state.error ? <ErrorState error={state.error} />
          : state.url ? (
            doc.contentType.startsWith('image/')
              ? <img src={state.url} alt={doc.title} className="mx-auto h-full max-w-full object-contain" />
              : <iframe src={state.url} title={doc.title} className="h-full w-full" />
          ) : null}
        </div>
        {state.blob && <div className="flex justify-end"><Button onClick={() => saveBlob(state.blob!, doc.fileName)}><Download /> Скачать</Button></div>}
      </DialogContent>
    </Dialog>
  )
}
