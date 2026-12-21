import { useEffect, useState } from 'react'
import { useForm } from 'react-hook-form'
import { zodResolver } from '@hookform/resolvers/zod'
import { useMutation } from '@tanstack/react-query'
import { z } from 'zod'
import { toast } from 'sonner'
import * as org from '@/api/organization'
import type { Invitation, Role, User } from '@/api/types'
import { useCurrentUser } from '@/auth/AuthContext'
import { assignableRoles } from '@/auth/permissions'
import { Button } from '@/components/ui/button'
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from '@/components/ui/dialog'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'
import { NativeSelect } from '@/components/ui/native-select'
import { CopyField } from '@/components/common/CopyField'
import { useChangeRole, useDepartments, useInvalidateOrg, useTeams } from '@/hooks/queries'
import { ROLE_LABELS } from '@/lib/constants'
import { formatDateTime } from '@/lib/format'

function FieldError({ msg }: { msg?: string }) { return msg ? <p role="alert" className="text-xs text-destructive">{msg}</p> : null }

/** Выбор отдела и команды: команды фильтруются по отделу, потому что сервер отклоняет несоответствие. */
function PlacementFields({ departmentId, teamId, onChange, idPrefix }: {
  departmentId: string; teamId: string; onChange: (d: string, t: string) => void; idPrefix: string
}) {
  const { data: depts = [] } = useDepartments()
  const { data: teams = [] } = useTeams(departmentId ? Number(departmentId) : undefined, !!departmentId)
  return (
    <div className="grid gap-4 sm:grid-cols-2">
      <div className="space-y-1.5">
        <Label htmlFor={`${idPrefix}-dept`}>Отдел</Label>
        <NativeSelect id={`${idPrefix}-dept`} value={departmentId} onChange={(e) => onChange(e.target.value, '')}>
          <option value="">Без отдела</option>
          {depts.map((d) => <option key={d.id} value={d.id}>{d.name}</option>)}
        </NativeSelect>
      </div>
      <div className="space-y-1.5">
        <Label htmlFor={`${idPrefix}-team`}>Команда</Label>
        <NativeSelect id={`${idPrefix}-team`} value={teamId} disabled={!departmentId} onChange={(e) => onChange(departmentId, e.target.value)}>
          <option value="">Без команды</option>
          {teams.map((t) => <option key={t.id} value={t.id}>{t.name}</option>)}
        </NativeSelect>
      </div>
    </div>
  )
}

// ---------------------------------------------------------------- приглашение
const inviteSchema = z.object({
  email: z.string().trim().min(1, 'Введите email').email('Некорректный email').max(256),
  role: z.string().min(1, 'Выберите роль'),
})

export function InviteDialog({ open, onOpenChange }: { open: boolean; onOpenChange: (o: boolean) => void }) {
  const me = useCurrentUser()
  const roles = assignableRoles(me)
  const invalidate = useInvalidateOrg()
  const [place, setPlace] = useState({ d: '', t: '' })
  const [result, setResult] = useState<Invitation | null>(null)
  const form = useForm<z.infer<typeof inviteSchema>>({ resolver: zodResolver(inviteSchema), defaultValues: { email: '', role: 'Employee' } })
  const invite = useMutation({
    mutationFn: (v: z.infer<typeof inviteSchema>) => org.inviteEmployee({
      email: v.email.trim(), role: v.role as Role, departmentId: place.d ? Number(place.d) : null, teamId: place.t ? Number(place.t) : null,
    }),
    onSuccess: async (r) => { setResult(r); toast.success('Приглашение создано'); await invalidate() },
  })
  function close(o: boolean) { onOpenChange(o); if (!o) { setResult(null); form.reset(); setPlace({ d: '', t: '' }) } }
  const link = result ? `${window.location.origin}/accept-invitation?token=${encodeURIComponent(result.token)}` : ''

  return (
    <Dialog open={open} onOpenChange={close}>
      <DialogContent className="sm:max-w-lg">
        <DialogHeader>
          <DialogTitle>{result ? 'Приглашение создано' : 'Пригласить сотрудника'}</DialogTitle>
          <DialogDescription>{result ? 'Письма система не отправляет: передайте ссылку сотруднику сами.' : 'Сотрудник сам задаст пароль по ссылке из приглашения.'}</DialogDescription>
        </DialogHeader>
        {result ? (
          <div className="space-y-4">
            <CopyField label={`Ссылка для ${result.email} (${ROLE_LABELS[result.role]})`} value={link} />
            <p className="text-xs text-muted-foreground">Ссылка показывается один раз и действует до {formatDateTime(result.expiresAt)}.</p>
            <DialogFooter><Button onClick={() => close(false)}>Готово</Button></DialogFooter>
          </div>
        ) : (
          <form className="space-y-4" noValidate onSubmit={form.handleSubmit((v) => invite.mutate(v))}>
            <div className="space-y-1.5">
              <Label htmlFor="inv-email">Email *</Label>
              <Input id="inv-email" type="email" autoComplete="off" {...form.register('email')} aria-invalid={!!form.formState.errors.email} />
              <FieldError msg={form.formState.errors.email?.message} />
            </div>
            <div className="space-y-1.5">
              <Label htmlFor="inv-role">Роль *</Label>
              <NativeSelect id="inv-role" {...form.register('role')}>
                {roles.map((r) => <option key={r} value={r}>{ROLE_LABELS[r]}</option>)}
              </NativeSelect>
              <FieldError msg={form.formState.errors.role?.message} />
            </div>
            <PlacementFields idPrefix="inv" departmentId={place.d} teamId={place.t} onChange={(d, t) => setPlace({ d, t })} />
            <DialogFooter>
              <Button type="button" variant="outline" onClick={() => close(false)}>Отмена</Button>
              <Button type="submit" disabled={invite.isPending}>{invite.isPending ? 'Создаём…' : 'Создать приглашение'}</Button>
            </DialogFooter>
          </form>
        )}
      </DialogContent>
    </Dialog>
  )
}

// ---------------------------------------------------------------- редактирование
const editSchema = z.object({
  fullName: z.string().trim().min(2, 'Минимум 2 символа').max(150),
  position: z.string().max(150).optional(),
})

export function EditEmployeeDialog({ user, open, onOpenChange }: { user: User; open: boolean; onOpenChange: (o: boolean) => void }) {
  const invalidate = useInvalidateOrg()
  const [place, setPlace] = useState({ d: String(user.departmentId ?? ''), t: String(user.teamId ?? '') })
  const form = useForm<z.infer<typeof editSchema>>({ resolver: zodResolver(editSchema), defaultValues: { fullName: user.fullName, position: user.position ?? '' } })
  useEffect(() => {
    if (open) { form.reset({ fullName: user.fullName, position: user.position ?? '' }); setPlace({ d: String(user.departmentId ?? ''), t: String(user.teamId ?? '') }) }
  }, [open, user]) // eslint-disable-line react-hooks/exhaustive-deps
  const save = useMutation({
    mutationFn: (v: z.infer<typeof editSchema>) => org.updateEmployee(user.id, {
      fullName: v.fullName.trim(), position: v.position?.trim() || null, departmentId: place.d ? Number(place.d) : null, teamId: place.t ? Number(place.t) : null,
    }),
    onSuccess: async () => { toast.success('Данные сохранены'); await invalidate(); onOpenChange(false) },
  })
  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      <DialogContent className="sm:max-w-lg">
        <DialogHeader><DialogTitle>Редактирование сотрудника</DialogTitle><DialogDescription>{user.email}</DialogDescription></DialogHeader>
        <form className="space-y-4" noValidate onSubmit={form.handleSubmit((v) => save.mutate(v))}>
          <div className="space-y-1.5"><Label htmlFor="ed-name">ФИО *</Label><Input id="ed-name" {...form.register('fullName')} /><FieldError msg={form.formState.errors.fullName?.message} /></div>
          <div className="space-y-1.5"><Label htmlFor="ed-pos">Должность</Label><Input id="ed-pos" {...form.register('position')} /></div>
          <PlacementFields idPrefix="ed" departmentId={place.d} teamId={place.t} onChange={(d, t) => setPlace({ d, t })} />
          <DialogFooter>
            <Button type="button" variant="outline" onClick={() => onOpenChange(false)}>Отмена</Button>
            <Button type="submit" disabled={save.isPending}>{save.isPending ? 'Сохраняем…' : 'Сохранить'}</Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  )
}

// ---------------------------------------------------------------- смена роли
export function ChangeRoleDialog({ user, open, onOpenChange }: { user: User; open: boolean; onOpenChange: (o: boolean) => void }) {
  const me = useCurrentUser()
  const roles = assignableRoles(me)
  const [role, setRole] = useState<Role>(user.role)
  const change = useChangeRole()
  useEffect(() => { if (open) setRole(user.role) }, [open, user.role])
  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      <DialogContent className="sm:max-w-md">
        <DialogHeader>
          <DialogTitle>Сменить роль</DialogTitle>
          <DialogDescription>{user.fullName}. После смены текущие сеансы сотрудника будут закрыты, ему придётся войти заново.</DialogDescription>
        </DialogHeader>
        <div className="space-y-1.5">
          <Label htmlFor="role-select">Новая роль</Label>
          <NativeSelect id="role-select" value={role} onChange={(e) => setRole(e.target.value as Role)}>
            {roles.map((r) => <option key={r} value={r}>{ROLE_LABELS[r]}</option>)}
          </NativeSelect>
        </div>
        <DialogFooter>
          <Button variant="outline" onClick={() => onOpenChange(false)}>Отмена</Button>
          <Button disabled={change.isPending || role === user.role}
            onClick={() => change.mutate({ id: user.id, role }, { onSuccess: () => { toast.success('Роль изменена'); onOpenChange(false) } })}>
            {change.isPending ? 'Сохраняем…' : 'Сменить роль'}
          </Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  )
}
