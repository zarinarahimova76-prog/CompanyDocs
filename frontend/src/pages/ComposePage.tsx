import { useState } from 'react'
import { useNavigate } from 'react-router-dom'
import { Controller, useForm } from 'react-hook-form'
import { zodResolver } from '@hookform/resolvers/zod'
import { useMutation } from '@tanstack/react-query'
import { z } from 'zod'
import { Info, Loader2, Send } from 'lucide-react'
import { toast } from 'sonner'
import { uploadDocument } from '@/api/documents'
import { ApiError } from '@/api/errors'
import type { Confidentiality, DocumentCategory, RecipientSelection } from '@/api/types'
import { Button } from '@/components/ui/button'
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/card'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'
import { NativeSelect } from '@/components/ui/native-select'
import { Textarea } from '@/components/ui/textarea'
import { PageHeader } from '@/components/common/PageHeader'
import { FileDropzone, validateFile } from '@/components/documents/FileDropzone'
import { RecipientPicker, emptySelection, selectionError } from '@/components/documents/RecipientPicker'
import { useCurrentUser } from '@/auth/AuthContext'
import { can } from '@/auth/permissions'
import { useInvalidateDocuments } from '@/hooks/queries'
import { CATEGORY_LABELS, CONFIDENTIALITY_LABELS } from '@/lib/constants'
import { Progress } from '@/components/ui/progress'
import { RequireAccess } from '@/auth/ProtectedRoute'

const schema = z.object({
  title: z.string().trim().min(2, 'Название: минимум 2 символа').max(200, 'Название: не более 200 символов'),
  description: z.string().max(2000, 'Описание: не более 2000 символов').optional(),
  category: z.string(),
  confidentiality: z.string(),
  file: z.custom<File>((v) => v instanceof File, 'Выберите файл').superRefine((f, ctx) => {
    const problem = validateFile(f)
    if (problem) ctx.addIssue({ code: 'custom', message: problem })
  }),
  selection: z.custom<RecipientSelection>().superRefine((s, ctx) => {
    const problem = selectionError(s)
    if (problem) ctx.addIssue({ code: 'custom', message: problem })
  }),
})
type Values = z.infer<typeof schema>

export function ComposePage() {
  return <RequireAccess allow={can.useDocuments}><Compose /></RequireAccess>
}

function Compose() {
  const navigate = useNavigate()
  const me = useCurrentUser()
  const invalidate = useInvalidateDocuments()
  const [progress, setProgress] = useState<number | null>(null)

  const form = useForm<Values>({
    resolver: zodResolver(schema),
    defaultValues: { title: '', description: '', category: 'General', confidentiality: 'Internal', file: undefined, selection: emptySelection },
  })
  const { errors } = form.formState

  const send = useMutation({
    mutationFn: (v: Values) => uploadDocument({
      file: v.file, title: v.title.trim(), description: v.description?.trim() || undefined,
      category: v.category as DocumentCategory, confidentiality: v.confidentiality as Confidentiality, selection: v.selection,
    }, setProgress),
    onSuccess: async (doc) => {
      await invalidate()
      toast.success('Документ отправлен', { description: `Получателей: ${doc.recipients?.length ?? 0}` })
      navigate(`/documents/${doc.id}`)
    },
    onError: (e) => {
      setProgress(null)
      // Ошибки полей с сервера (File, Title, ...) показываем у соответствующих полей.
      if (e instanceof ApiError) {
        for (const [key, msgs] of Object.entries(e.fieldErrors)) {
          const name = key.charAt(0).toLowerCase() + key.slice(1)
          if (name === 'file' || name === 'title' || name === 'description') form.setError(name, { message: msgs[0] })
        }
      }
    },
  })

  const confidentiality = form.watch('confidentiality')
  const distribution = form.watch('selection').distribution
  const wide = ['Department', 'Team', 'EntireCompany'].includes(distribution)
  const busy = send.isPending

  return (
    <>
      <PageHeader title="Отправка документа" description="Загрузите файл и выберите, кто его получит." />
      <form onSubmit={form.handleSubmit((v) => send.mutate(v))} noValidate className="grid gap-6 lg:grid-cols-[1fr_1.1fr]">
        <div className="space-y-6">
          <Card>
            <CardHeader><CardTitle>Файл</CardTitle></CardHeader>
            <CardContent>
              <Controller control={form.control} name="file" render={({ field }) => (
                <FileDropzone file={field.value ?? null} disabled={busy} error={errors.file?.message}
                  onChange={(f) => {
                    field.onChange(f ?? undefined)
                    if (f && !form.getValues('title')) form.setValue('title', f.name.replace(/\.[^.]+$/, ''), { shouldValidate: true })
                  }} />
              )} />
              {errors.file && <p role="alert" className="mt-2 text-xs text-destructive">{errors.file.message}</p>}
            </CardContent>
          </Card>

          <Card>
            <CardHeader><CardTitle>Описание</CardTitle></CardHeader>
            <CardContent className="space-y-4">
              <div className="space-y-1.5">
                <Label htmlFor="title">Название *</Label>
                <Input id="title" disabled={busy} aria-invalid={!!errors.title} {...form.register('title')} />
                {errors.title && <p role="alert" className="text-xs text-destructive">{errors.title.message}</p>}
              </div>
              <div className="space-y-1.5">
                <Label htmlFor="description">Комментарий для получателей</Label>
                <Textarea id="description" rows={3} disabled={busy} placeholder="Необязательно" {...form.register('description')} />
                {errors.description && <p role="alert" className="text-xs text-destructive">{errors.description.message}</p>}
              </div>
              <div className="grid gap-4 xl:grid-cols-2">
                <div className="space-y-1.5">
                  <Label htmlFor="category">Категория</Label>
                  <NativeSelect id="category" disabled={busy} {...form.register('category')}>
                    {(Object.keys(CATEGORY_LABELS) as DocumentCategory[]).map((c) => <option key={c} value={c}>{CATEGORY_LABELS[c]}</option>)}
                  </NativeSelect>
                </div>
                <div className="space-y-1.5">
                  <Label htmlFor="confidentiality">Конфиденциальность</Label>
                  <NativeSelect id="confidentiality" disabled={busy} {...form.register('confidentiality')}>
                    {(Object.keys(CONFIDENTIALITY_LABELS) as Confidentiality[]).map((c) => <option key={c} value={c}>{CONFIDENTIALITY_LABELS[c]}</option>)}
                  </NativeSelect>
                </div>
              </div>
            </CardContent>
          </Card>
        </div>

        <div className="space-y-6">
          <Card>
            <CardHeader><CardTitle>Получатели</CardTitle></CardHeader>
            <CardContent className="space-y-3">
              <Controller control={form.control} name="selection" render={({ field }) => (
                <RecipientPicker value={field.value} onChange={field.onChange} idPrefix="compose" />
              )} />
              {errors.selection && <p role="alert" className="text-xs text-destructive">{errors.selection.message}</p>}
              {confidentiality === 'HighlyConfidential' && wide && (
                <p className="flex gap-2 rounded-lg bg-amber-50 p-3 text-xs text-amber-800">
                  <Info className="mt-0.5 size-4 shrink-0" /> Строго конфиденциальные документы нельзя рассылать на отдел, команду или всю компанию: выберите конкретных сотрудников или роли.
                </p>
              )}
              <p className="text-xs text-muted-foreground">Вы ({me.fullName}) сохраняете доступ как отправитель. Права на выбранный способ рассылки проверит сервер.</p>
            </CardContent>
          </Card>

          {progress !== null && (
            <Card>
              <CardContent className="space-y-2 pt-4" role="status">
                <div className="flex justify-between text-sm"><span>{progress < 100 ? 'Загрузка файла…' : 'Сервер проверяет и сохраняет файл…'}</span><span className="tabular-nums">{progress}%</span></div>
                <Progress value={progress} />
              </CardContent>
            </Card>
          )}

          <div className="flex justify-end gap-2">
            <Button type="button" variant="outline" size="lg" disabled={busy} onClick={() => navigate(-1)}>Отмена</Button>
            <Button type="submit" size="lg" disabled={busy}>
              {busy ? <><Loader2 className="animate-spin" /> Отправка…</> : <><Send /> Отправить</>}
            </Button>
          </div>
        </div>
      </form>
    </>
  )
}
