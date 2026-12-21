import { useState } from 'react'
import { useForm } from 'react-hook-form'
import { zodResolver } from '@hookform/resolvers/zod'
import { useMutation } from '@tanstack/react-query'
import { z } from 'zod'
import { toast } from 'sonner'
import { createCompany } from '@/api/organization'
import type { CreateCompanyResponse } from '@/api/types'
import { Button } from '@/components/ui/button'
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from '@/components/ui/dialog'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'
import { Textarea } from '@/components/ui/textarea'
import { CopyField } from '@/components/common/CopyField'
import { formatDateTime } from '@/lib/format'

const schema = z.object({
  name: z.string().trim().min(2, 'Минимум 2 символа').max(200),
  description: z.string().max(2000).optional(),
  directorEmail: z.string().trim().min(1, 'Введите email').email('Некорректный email'),
})
type Values = z.infer<typeof schema>

export function CreateCompanyDialog({ open, onOpenChange }: { open: boolean; onOpenChange: (o: boolean) => void }) {
  const [result, setResult] = useState<CreateCompanyResponse | null>(null)
  const form = useForm<Values>({ resolver: zodResolver(schema), defaultValues: { name: '', description: '', directorEmail: '' } })
  const create = useMutation({
    mutationFn: (v: Values) => createCompany({ name: v.name.trim(), description: v.description?.trim() || null, directorEmail: v.directorEmail.trim() }),
    onSuccess: (r) => { setResult(r); toast.success(`Компания «${r.company.name}» создана`) },
  })
  function close(o: boolean) { onOpenChange(o); if (!o) { setResult(null); form.reset() } }

  return (
    <Dialog open={open} onOpenChange={close}>
      <DialogContent className="sm:max-w-md">
        <DialogHeader>
          <DialogTitle>{result ? 'Компания создана' : 'Новая компания'}</DialogTitle>
          <DialogDescription>{result ? 'Передайте директору токен приглашения: письма система не отправляет.' : 'Директор получит приглашение для завершения регистрации.'}</DialogDescription>
        </DialogHeader>
        {result ? (
          <div className="space-y-4">
            <CopyField label={`Токен приглашения для ${result.directorInvitation.email}`} value={result.directorInvitation.token} />
            <p className="text-xs text-muted-foreground">Токен показывается один раз и действует до {formatDateTime(result.directorInvitation.expiresAt)}. Директор вводит его на странице принятия приглашения (API: <code>POST /api/auth/accept-invitation</code>).</p>
            <DialogFooter><Button onClick={() => close(false)}>Готово</Button></DialogFooter>
          </div>
        ) : (
          <form className="space-y-4" noValidate onSubmit={form.handleSubmit((v) => create.mutate(v))}>
            <div className="space-y-1.5"><Label htmlFor="cc-name">Название *</Label><Input id="cc-name" {...form.register('name')} aria-invalid={!!form.formState.errors.name} />
              {form.formState.errors.name && <p role="alert" className="text-xs text-destructive">{form.formState.errors.name.message}</p>}</div>
            <div className="space-y-1.5"><Label htmlFor="cc-desc">Описание</Label><Textarea id="cc-desc" rows={2} {...form.register('description')} /></div>
            <div className="space-y-1.5"><Label htmlFor="cc-email">Email директора *</Label><Input id="cc-email" type="email" {...form.register('directorEmail')} aria-invalid={!!form.formState.errors.directorEmail} />
              {form.formState.errors.directorEmail && <p role="alert" className="text-xs text-destructive">{form.formState.errors.directorEmail.message}</p>}</div>
            <DialogFooter>
              <Button type="button" variant="outline" onClick={() => close(false)}>Отмена</Button>
              <Button type="submit" disabled={create.isPending}>{create.isPending ? 'Создаём…' : 'Создать'}</Button>
            </DialogFooter>
          </form>
        )}
      </DialogContent>
    </Dialog>
  )
}
