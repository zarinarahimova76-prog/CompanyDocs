import { useEffect } from 'react'
import { useNavigate } from 'react-router-dom'
import { useForm } from 'react-hook-form'
import { zodResolver } from '@hookform/resolvers/zod'
import { useMutation } from '@tanstack/react-query'
import { z } from 'zod'
import { Building2, LogOut, Mail, Network, Users } from 'lucide-react'
import { toast } from 'sonner'
import * as org from '@/api/organization'
import { useAuth, useCurrentUser } from '@/auth/AuthContext'
import { can } from '@/auth/permissions'
import { Button } from '@/components/ui/button'
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card'
import { Checkbox } from '@/components/ui/checkbox'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'
import { Skeleton } from '@/components/ui/skeleton'
import { Textarea } from '@/components/ui/textarea'
import { RoleBadge } from '@/components/common/Badges'
import { PageHeader } from '@/components/common/PageHeader'
import { UserAvatar } from '@/components/common/UserAvatar'
import { useCompany, useDepartments, useInvalidateOrg, useTeams } from '@/hooks/queries'

const ROLE_HINT: Record<string, string> = {
  SuperAdmin: 'Создаёт компании и управляет структурой. С документами не работает.',
  Director: 'Управляет компанией, структурой и сотрудниками. Рассылает документы любой аудитории.',
  DeputyDirector: 'Управляет структурой и сотрудниками. Рассылает документы любой аудитории.',
  DepartmentHead: 'Управляет командами своего отдела, рассылает на отдел и команды.',
  HRManager: 'Приглашает и ведёт сотрудников, рассылает на отделы.',
  TeamLead: 'Отправляет документы своей команде и руководству.',
  Accountant: 'Отправляет документы конкретным сотрудникам и руководству.',
  Employee: 'Отправляет документы конкретным сотрудникам своего отдела и руководству.',
}

export function ProfilePage() {
  const user = useCurrentUser()
  const { logout } = useAuth()
  const navigate = useNavigate()
  const company = useCompany(user.companyId)
  const { data: depts = [] } = useDepartments()
  const { data: teams = [] } = useTeams()

  return (
    <>
      <PageHeader title="Профиль" description="Ваша учётная запись." actions={
        <Button variant="outline" onClick={async () => { await logout(); toast.success('Вы вышли из системы'); navigate('/login', { replace: true }) }}><LogOut /> Выйти</Button>} />
      <div className="grid gap-6 lg:grid-cols-2">
        <Card>
          <CardContent className="space-y-5">
            <div className="flex items-center gap-4">
              <UserAvatar name={user.fullName} className="size-16 text-xl" />
              <div className="min-w-0"><h2 className="truncate text-lg font-semibold">{user.fullName}</h2><div className="mt-1.5"><RoleBadge role={user.role} /></div></div>
            </div>
            <p className="rounded-lg bg-muted/60 p-3 text-sm text-muted-foreground">{ROLE_HINT[user.role]} Роль не даёт автоматического доступа к чужим документам.</p>
            <dl className="space-y-3 text-sm">
              <Line icon={Mail} label="Email">{user.email}</Line>
              <Line icon={Building2} label="Компания">{company.isLoading ? <Skeleton className="h-4 w-32" /> : company.data?.name ?? '—'}</Line>
              <Line icon={Network} label="Отдел">{depts.find((d) => d.id === user.departmentId)?.name ?? '—'}</Line>
              <Line icon={Users} label="Команда">{teams.find((t) => t.id === user.teamId)?.name ?? '—'}</Line>
              {user.position && <Line icon={Users} label="Должность">{user.position}</Line>}
            </dl>
            <p className="text-xs text-muted-foreground">Роль, отдел и должность изменяет директор или HR-менеджер. Смена пароля через интерфейс пока не предусмотрена сервером.</p>
          </CardContent>
        </Card>
        {can.editCompany(user) && company.data && <CompanySettings company={company.data} />}
      </div>
    </>
  )
}

function Line({ icon: Icon, label, children }: { icon: typeof Mail; label: string; children: React.ReactNode }) {
  return <div className="flex items-center gap-3"><Icon className="size-4 text-muted-foreground" /><dt className="w-24 text-muted-foreground">{label}</dt><dd className="min-w-0 flex-1 truncate font-medium">{children}</dd></div>
}

const schema = z.object({ name: z.string().trim().min(2, 'Минимум 2 символа').max(200), description: z.string().max(2000).optional(), allowDocumentComments: z.boolean() })

function CompanySettings({ company }: { company: { id: number; name: string; description: string | null; allowDocumentComments: boolean } }) {
  const invalidate = useInvalidateOrg()
  const form = useForm<z.infer<typeof schema>>({ resolver: zodResolver(schema), defaultValues: { name: company.name, description: company.description ?? '', allowDocumentComments: company.allowDocumentComments } })
  useEffect(() => { form.reset({ name: company.name, description: company.description ?? '', allowDocumentComments: company.allowDocumentComments }) }, [company]) // eslint-disable-line react-hooks/exhaustive-deps
  const save = useMutation({
    mutationFn: (v: z.infer<typeof schema>) => org.updateCompany(company.id, { name: v.name.trim(), description: v.description?.trim() || null, allowDocumentComments: v.allowDocumentComments }),
    onSuccess: async () => { toast.success('Настройки компании сохранены'); await invalidate() },
  })
  return (
    <Card>
      <CardHeader><CardTitle>Настройки компании</CardTitle><CardDescription>Доступны директору.</CardDescription></CardHeader>
      <CardContent>
        <form className="space-y-4" noValidate onSubmit={form.handleSubmit((v) => save.mutate(v))}>
          <div className="space-y-1.5"><Label htmlFor="c-name">Название</Label><Input id="c-name" {...form.register('name')} />
            {form.formState.errors.name && <p role="alert" className="text-xs text-destructive">{form.formState.errors.name.message}</p>}</div>
          <div className="space-y-1.5"><Label htmlFor="c-desc">Описание</Label><Textarea id="c-desc" rows={3} {...form.register('description')} /></div>
          <div className="flex items-start gap-2">
            <Checkbox id="c-comments" checked={form.watch('allowDocumentComments')} onCheckedChange={(c) => form.setValue('allowDocumentComments', !!c, { shouldDirty: true })} />
            <Label htmlFor="c-comments" className="cursor-pointer leading-snug">Разрешить комментарии к документам</Label>
          </div>
          <div className="flex justify-end"><Button type="submit" disabled={save.isPending || !form.formState.isDirty}>{save.isPending ? 'Сохраняем…' : 'Сохранить'}</Button></div>
        </form>
      </CardContent>
    </Card>
  )
}
