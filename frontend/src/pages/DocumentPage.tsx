import { useState } from 'react'
import { Link, useNavigate, useParams } from 'react-router-dom'
import { useForm } from 'react-hook-form'
import { zodResolver } from '@hookform/resolvers/zod'
import { useMutation } from '@tanstack/react-query'
import { z } from 'zod'
import { ArrowLeft, CheckCheck, Download, Eye, Loader2, MessageSquare, RotateCcw, Trash2, UserMinus, UserPlus } from 'lucide-react'
import { toast } from 'sonner'
import { fetchDocumentFile, saveBlob } from '@/api/documents'
import type { DocumentDetails, Recipient } from '@/api/types'
import { useCurrentUser } from '@/auth/AuthContext'
import { Button } from '@/components/ui/button'
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/card'
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from '@/components/ui/dialog'
import { Skeleton } from '@/components/ui/skeleton'
import { Tabs, TabsContent, TabsList, TabsTrigger } from '@/components/ui/tabs'
import { Textarea } from '@/components/ui/textarea'
import { ActionBadge, ConfidentialityBadge, StatusBadge } from '@/components/common/Badges'
import { ConfirmDialog } from '@/components/common/ConfirmDialog'
import { EmptyState, ErrorState } from '@/components/common/States'
import { UserAvatar } from '@/components/common/UserAvatar'
import { FileIcon } from '@/components/documents/DocumentRow'
import { FilePreview, canPreview } from '@/components/documents/FilePreview'
import { RecipientPicker, emptySelection, selectionError } from '@/components/documents/RecipientPicker'
import {
  useAcknowledge, useAddComment, useAddRecipients, useComments, useCompany, useDeleteDocument, useDepartments, useDocument,
  useHistory, useInvalidateDocuments, useRevokeRecipient, useTeams,
} from '@/hooks/queries'
import { CATEGORY_LABELS, DISTRIBUTION_LABELS, ROLE_LABELS } from '@/lib/constants'
import { formatBytes, formatDateTime } from '@/lib/format'
import type { RecipientSelection, Role } from '@/api/types'

export function DocumentPage() {
  const id = Number(useParams().id)
  const q = useDocument(id)
  if (!Number.isInteger(id) || id <= 0) return <ErrorState error={{ status: 404 }} />
  return (
    <>
      <Link to="/documents/received" className="mb-4 inline-flex items-center gap-1.5 text-sm text-muted-foreground hover:text-foreground"><ArrowLeft className="size-4" /> К документам</Link>
      {q.isLoading ? <Loading /> : q.isError ? <ErrorState error={q.error} onRetry={() => q.refetch()} /> : q.data ? <Details doc={q.data} /> : null}
    </>
  )
}

function Loading() {
  return <div className="space-y-4"><Skeleton className="h-24 w-full" /><Skeleton className="h-64 w-full" /></div>
}

function Details({ doc }: { doc: DocumentDetails }) {
  const me = useCurrentUser()
  const navigate = useNavigate()
  const invalidate = useInvalidateDocuments()
  const [preview, setPreview] = useState(false)
  const [confirmDelete, setConfirmDelete] = useState(false)
  const [addOpen, setAddOpen] = useState(false)
  const ack = useAcknowledge(doc.id)
  const del = useDeleteDocument()

  const download = useMutation({
    mutationFn: async () => {
      const { blob, fileName } = await fetchDocumentFile(doc.id, doc.fileName)
      saveBlob(blob, fileName)
    },
    onSuccess: async () => { toast.success('Файл скачан'); await invalidate() },
  })

  const canAck = !doc.isSender && (doc.myStatus === 'Sent' || doc.myStatus === 'Viewed')
  const activeRecipients = (doc.recipients ?? []).filter((r) => r.status !== 'Revoked')

  return (
    <div className="grid gap-6 lg:grid-cols-[1fr_20rem]">
      <div className="min-w-0 space-y-6">
        <Card>
          <CardContent className="space-y-5">
            <div className="flex items-start gap-4">
              <FileIcon name={doc.fileName} className="size-12" />
              <div className="min-w-0 flex-1">
                <h1 className="text-xl font-semibold tracking-tight break-words">{doc.title}</h1>
                <p className="mt-1 truncate text-sm text-muted-foreground">{doc.fileName} · {formatBytes(doc.sizeBytes)}</p>
                <div className="mt-3 flex flex-wrap gap-1.5">
                  <ConfidentialityBadge level={doc.confidentiality} />
                  {doc.myStatus && <StatusBadge status={doc.myStatus} />}
                </div>
              </div>
            </div>
            {doc.description && <p className="rounded-lg bg-muted/60 p-3 text-sm whitespace-pre-wrap">{doc.description}</p>}
            <div className="flex flex-wrap gap-2">
              <Button onClick={() => download.mutate()} disabled={download.isPending}>
                {download.isPending ? <Loader2 className="animate-spin" /> : <Download />} Скачать
              </Button>
              {canPreview(doc.contentType) && <Button variant="outline" onClick={() => setPreview(true)}><Eye /> Просмотр</Button>}
              {canAck && <Button variant="outline" onClick={() => ack.mutate(undefined, { onSuccess: () => toast.success('Получение подтверждено') })} disabled={ack.isPending}>
                {ack.isPending ? <Loader2 className="animate-spin" /> : <CheckCheck />} Подтвердить получение</Button>}
              {doc.isSender && <Button variant="outline" onClick={() => setAddOpen(true)}><UserPlus /> Добавить получателей</Button>}
              {doc.isSender && <Button variant="ghost" className="text-destructive hover:text-destructive" onClick={() => setConfirmDelete(true)}><Trash2 /> Удалить</Button>}
            </div>
          </CardContent>
        </Card>

        <Tabs defaultValue={doc.isSender ? 'recipients' : 'comments'}>
          <TabsList>
            {doc.isSender && <TabsTrigger value="recipients">Получатели · {activeRecipients.length}</TabsTrigger>}
            {doc.isSender && <TabsTrigger value="history">История</TabsTrigger>}
            <TabsTrigger value="comments">Комментарии</TabsTrigger>
          </TabsList>
          {doc.isSender && <TabsContent value="recipients" className="mt-4"><Recipients doc={doc} /></TabsContent>}
          {doc.isSender && <TabsContent value="history" className="mt-4"><History id={doc.id} /></TabsContent>}
          <TabsContent value="comments" className="mt-4"><Comments id={doc.id} companyId={me.companyId} /></TabsContent>
        </Tabs>
      </div>

      <aside className="space-y-6">
        <Card>
          <CardHeader><CardTitle>Сведения</CardTitle></CardHeader>
          <CardContent>
            <dl className="space-y-3 text-sm">
              <Row label="Отправитель">
                <span className="flex items-center gap-2"><UserAvatar name={doc.sender.fullName} className="size-6 text-[10px]" /><span>{doc.sender.fullName}{doc.isSender && ' (вы)'}</span></span>
                {doc.sender.position && <span className="text-xs text-muted-foreground">{doc.sender.position}</span>}
              </Row>
              <Row label="Отправлен">{formatDateTime(doc.sentAt)}</Row>
              <Row label="Категория">{CATEGORY_LABELS[doc.category]}</Row>
              <Row label="Способ рассылки">{DISTRIBUTION_LABELS[doc.distribution]}</Row>
              <Row label="Тип файла">{doc.contentType}</Row>
            </dl>
          </CardContent>
        </Card>
        {doc.isSender && doc.permissions && doc.permissions.length > 0 && <Rules doc={doc} />}
      </aside>

      <FilePreview doc={doc} open={preview} onOpenChange={setPreview} />
      <AddRecipientsDialog doc={doc} open={addOpen} onOpenChange={setAddOpen} />
      <ConfirmDialog
        open={confirmDelete} onOpenChange={setConfirmDelete} destructive pending={del.isPending}
        title="Удалить документ?" confirmLabel="Удалить"
        description="Документ исчезнет у всех получателей, файл будет удалён с сервера. Запись в журнале сохранится. Действие нельзя отменить."
        onConfirm={() => del.mutate(doc.id, { onSuccess: () => { toast.success('Документ удалён'); navigate('/documents/sent', { replace: true }) } })}
      />
    </div>
  )
}

function Row({ label, children }: { label: string; children: React.ReactNode }) {
  return <div className="space-y-0.5"><dt className="text-xs text-muted-foreground">{label}</dt><dd className="flex flex-col">{children}</dd></div>
}

function Rules({ doc }: { doc: DocumentDetails }) {
  const { data: depts = [] } = useDepartments()
  const { data: teams = [] } = useTeams()
  const items = (doc.permissions ?? []).filter((p) => p.targetType !== 'SelectedUsers').map((p) => {
    if (p.targetType === 'Department') return `Отдел: ${depts.find((d) => d.id === p.targetId)?.name ?? `#${p.targetId}`}`
    if (p.targetType === 'Team') return `Команда: ${teams.find((t) => t.id === p.targetId)?.name ?? `#${p.targetId}`}`
    if (p.targetType === 'SelectedRoles') return `Роль: ${ROLE_LABELS[p.targetRole as Role] ?? p.targetRole}`
    return 'Вся компания'
  })
  if (!items.length) return null
  return (
    <Card>
      <CardHeader><CardTitle>Правила рассылки</CardTitle></CardHeader>
      <CardContent><ul className="space-y-1.5 text-sm">{items.map((t, i) => <li key={i}>{t}</li>)}</ul></CardContent>
    </Card>
  )
}

function Recipients({ doc }: { doc: DocumentDetails }) {
  const revoke = useRevokeRecipient(doc.id)
  const restore = useAddRecipients(doc.id)
  const [target, setTarget] = useState<Recipient | null>(null)
  const list = doc.recipients ?? []
  if (!list.length) return <Card><EmptyState title="Получателей нет" description="Добавьте получателей кнопкой выше." /></Card>
  return (
    <Card className="gap-0 overflow-hidden p-0">
      <ul className="divide-y">
        {list.map((r) => (
          <li key={r.userId} className="flex flex-col gap-3 px-4 py-3 xl:flex-row xl:items-center">
            <div className="flex min-w-0 flex-1 items-center gap-3">
              <UserAvatar name={r.fullName} />
              <div className="min-w-0">
                <p className="truncate text-sm font-medium">{r.fullName}</p>
                <p className="text-xs text-muted-foreground">
                  {r.revokedAt ? `Доступ отозван ${formatDateTime(r.revokedAt)}`
                    : r.acknowledgedAt ? `Подтвердил ${formatDateTime(r.acknowledgedAt)}`
                    : r.downloadedAt ? `Скачал ${formatDateTime(r.downloadedAt)}`
                    : r.viewedAt ? `Открыл ${formatDateTime(r.viewedAt)}` : `Отправлено ${formatDateTime(r.sentAt)}`}
                </p>
              </div>
            </div>
            <div className="flex items-center gap-2">
              <StatusBadge status={r.status} />
              {r.status === 'Revoked' ? (
                <Button variant="outline" size="sm" disabled={restore.isPending}
                  onClick={() => restore.mutate({ ...emptySelection, userIds: [r.userId] }, { onSuccess: () => toast.success(`Доступ возвращён: ${r.fullName}`) })}>
                  <RotateCcw /> Вернуть
                </Button>
              ) : (
                <Button variant="outline" size="sm" onClick={() => setTarget(r)}><UserMinus /> Отозвать</Button>
              )}
            </div>
          </li>
        ))}
      </ul>
      <ConfirmDialog
        open={!!target} onOpenChange={(o) => !o && setTarget(null)} destructive pending={revoke.isPending}
        title="Отозвать доступ?" confirmLabel="Отозвать"
        description={<>{target?.fullName} больше не сможет открыть и скачать документ. Вернуть доступ можно в любой момент.</>}
        onConfirm={() => target && revoke.mutate(target.userId, { onSuccess: () => { toast.success('Доступ отозван'); setTarget(null) } })}
      />
    </Card>
  )
}

function AddRecipientsDialog({ doc, open, onOpenChange }: { doc: DocumentDetails; open: boolean; onOpenChange: (o: boolean) => void }) {
  const [selection, setSelection] = useState<RecipientSelection>(emptySelection)
  const [error, setError] = useState<string | null>(null)
  const add = useAddRecipients(doc.id)
  const existing = (doc.recipients ?? []).filter((r) => r.status !== 'Revoked').map((r) => r.userId)

  function submit() {
    const problem = selectionError(selection)
    if (problem) { setError(problem); return }
    setError(null)
    add.mutate(selection, {
      onSuccess: (list) => { toast.success('Получатели добавлены', { description: `Всего получателей: ${list.filter((r) => r.status !== 'Revoked').length}` }); onOpenChange(false); setSelection(emptySelection) },
    })
  }
  return (
    <Dialog open={open} onOpenChange={(o) => { if (!add.isPending) onOpenChange(o) }}>
      <DialogContent className="max-h-[90vh] overflow-y-auto sm:max-w-xl">
        <DialogHeader><DialogTitle>Добавить получателей</DialogTitle><DialogDescription>Новые получатели получат доступ сразу. Уже имеющие доступ не дублируются.</DialogDescription></DialogHeader>
        <RecipientPicker value={selection} onChange={setSelection} excludeUserIds={existing} idPrefix="add" />
        {error && <p role="alert" className="text-xs text-destructive">{error}</p>}
        <DialogFooter>
          <Button variant="outline" onClick={() => onOpenChange(false)} disabled={add.isPending}>Отмена</Button>
          <Button onClick={submit} disabled={add.isPending}>{add.isPending ? 'Добавляем…' : 'Добавить'}</Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  )
}

function History({ id }: { id: number }) {
  const q = useHistory(id, true)
  if (q.isLoading) return <Skeleton className="h-40 w-full" />
  if (q.isError) return <ErrorState error={q.error} onRetry={() => q.refetch()} />
  const items = q.data?.items ?? []
  if (!items.length) return <Card><EmptyState title="Событий пока нет" /></Card>
  return (
    <Card className="gap-0 p-0">
      <ol className="divide-y">
        {items.map((e) => (
          <li key={e.id} className="flex flex-col gap-1 px-4 py-3 sm:flex-row sm:items-center sm:gap-3">
            <ActionBadge action={e.action} />
            <p className="min-w-0 flex-1 text-sm"><span className="font-medium">{e.actorName}</span>{e.targetName && <> → {e.targetName}</>}</p>
            <time className="text-xs text-muted-foreground" dateTime={e.occurredAt}>{formatDateTime(e.occurredAt)}</time>
          </li>
        ))}
      </ol>
    </Card>
  )
}

const commentSchema = z.object({ text: z.string().trim().min(1, 'Введите текст').max(2000, 'Не более 2000 символов') })

function Comments({ id, companyId }: { id: number; companyId: number }) {
  const company = useCompany(companyId)
  const enabled = company.data?.allowDocumentComments ?? false
  const list = useComments(id, enabled)
  const add = useAddComment(id)
  const form = useForm<z.infer<typeof commentSchema>>({ resolver: zodResolver(commentSchema), defaultValues: { text: '' } })

  if (company.isLoading) return <Skeleton className="h-24 w-full" />
  if (!enabled) return <Card><EmptyState icon={<MessageSquare className="size-6" />} title="Комментарии отключены" description="Политика вашей компании не разрешает комментарии к документам." /></Card>
  return (
    <div className="space-y-4">
      <Card className="gap-0 p-0">
        {list.isLoading ? <Skeleton className="m-4 h-16" />
          : list.isError ? <ErrorState error={list.error} onRetry={() => list.refetch()} />
          : (list.data ?? []).length === 0 ? <EmptyState icon={<MessageSquare className="size-6" />} title="Комментариев пока нет" />
          : (
            <ul className="divide-y">
              {list.data!.map((c) => (
                <li key={c.id} className="flex gap-3 px-4 py-3">
                  <UserAvatar name={c.authorName} />
                  <div className="min-w-0 flex-1">
                    <p className="text-sm"><span className="font-medium">{c.authorName}</span> <span className="text-xs text-muted-foreground">{formatDateTime(c.createdAt)}</span></p>
                    <p className="mt-0.5 text-sm break-words whitespace-pre-wrap">{c.text}</p>
                  </div>
                </li>
              ))}
            </ul>
          )}
      </Card>
      <form className="space-y-2" noValidate onSubmit={form.handleSubmit((v) => add.mutate(v.text, { onSuccess: () => { form.reset(); toast.success('Комментарий добавлен') } }))}>
        <Textarea rows={3} placeholder="Написать комментарий" aria-label="Комментарий" {...form.register('text')} />
        {form.formState.errors.text && <p role="alert" className="text-xs text-destructive">{form.formState.errors.text.message}</p>}
        <div className="flex justify-end"><Button type="submit" disabled={add.isPending}>{add.isPending ? 'Отправка…' : 'Отправить'}</Button></div>
      </form>
    </div>
  )
}
