import { useEffect, useState } from 'react'
import { Link } from 'react-router-dom'
import { useForm } from 'react-hook-form'
import { zodResolver } from '@hookform/resolvers/zod'
import { useMutation } from '@tanstack/react-query'
import { z } from 'zod'
import { Building2, Pencil, Plus, UserCog, Users } from 'lucide-react'
import { toast } from 'sonner'
import * as org from '@/api/organization'
import type { Department, Role, Team } from '@/api/types'
import { useCurrentUser } from '@/auth/AuthContext'
import { can } from '@/auth/permissions'
import { Button } from '@/components/ui/button'
import { Card, CardAction, CardContent, CardHeader, CardTitle } from '@/components/ui/card'
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from '@/components/ui/dialog'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'
import { NativeSelect } from '@/components/ui/native-select'
import { Skeleton } from '@/components/ui/skeleton'
import { Textarea } from '@/components/ui/textarea'
import { EmptyState, ErrorState } from '@/components/common/States'
import { PageHeader } from '@/components/common/PageHeader'
import { UserName } from '@/components/common/UserName'
import { useDepartments, useEmployees, useInvalidateOrg, useTeams } from '@/hooks/queries'

export function StructurePage() {
  const me = useCurrentUser()
  const depts = useDepartments()
  const teams = useTeams()
  const [deptDialog, setDeptDialog] = useState<{ open: boolean; dept: Department | null }>({ open: false, dept: null })
  const [teamDialog, setTeamDialog] = useState<{ open: boolean; team: Team | null; departmentId: number | null }>({ open: false, team: null, departmentId: null })

  return (
    <>
      <PageHeader title="Отделы и команды" description="Структура вашей компании."
        actions={can.manageDepartments(me) ? <Button onClick={() => setDeptDialog({ open: true, dept: null })}><Plus /> Отдел</Button> : undefined} />
      {depts.isLoading ? <div className="grid gap-4 md:grid-cols-2"><Skeleton className="h-56" /><Skeleton className="h-56" /></div>
        : depts.isError ? <ErrorState error={depts.error} onRetry={() => depts.refetch()} />
        : depts.data!.length === 0 ? <Card><EmptyState icon={<Building2 className="size-6" />} title="Отделов пока нет" description="Создайте первый отдел, чтобы распределить сотрудников."
            action={can.manageDepartments(me) ? <Button onClick={() => setDeptDialog({ open: true, dept: null })}><Plus /> Создать отдел</Button> : undefined} /></Card>
        : (
          <div className="grid gap-4 lg:grid-cols-2">
            {depts.data!.map((d) => {
              const list = (teams.data ?? []).filter((t) => t.departmentId === d.id)
              return (
                <Card key={d.id}>
                  <CardHeader>
                    <CardTitle className="text-base">{d.name}</CardTitle>
                    {d.description && <p className="text-sm text-muted-foreground">{d.description}</p>}
                    {can.manageDepartments(me) && (
                      <CardAction><Button variant="ghost" size="icon-sm" aria-label={`Редактировать отдел ${d.name}`} onClick={() => setDeptDialog({ open: true, dept: d })}><Pencil /></Button></CardAction>
                    )}
                  </CardHeader>
                  <CardContent className="space-y-4">
                    <div className="flex flex-wrap items-center gap-x-5 gap-y-1 text-sm">
                      <span className="inline-flex items-center gap-1.5 text-muted-foreground"><UserCog className="size-4" /> Руководитель: <span className="font-medium text-foreground"><UserName id={d.headUserId} /></span></span>
                      <Link to={`/employees?departmentId=${d.id}`} className="inline-flex items-center gap-1.5 text-primary hover:underline"><Users className="size-4" /> Сотрудников: {d.employeeCount}</Link>
                    </div>
                    <div className="space-y-2">
                      <div className="flex items-center justify-between">
                        <p className="text-xs font-medium tracking-wider text-muted-foreground uppercase">Команды · {d.teamCount}</p>
                        {can.manageTeams(me) && <Button variant="ghost" size="xs" onClick={() => setTeamDialog({ open: true, team: null, departmentId: d.id })}><Plus /> Команда</Button>}
                      </div>
                      {list.length === 0 ? <p className="rounded-lg border border-dashed p-3 text-center text-sm text-muted-foreground">Команд нет</p> : (
                        <ul className="divide-y rounded-lg border">
                          {list.map((t) => (
                            <li key={t.id} className="flex items-center gap-3 px-3 py-2.5">
                              <div className="min-w-0 flex-1">
                                <p className="truncate text-sm font-medium">{t.name}</p>
                                <p className="truncate text-xs text-muted-foreground">Руководитель: <UserName id={t.leadUserId} /> · {t.employeeCount} сотр.</p>
                              </div>
                              {can.manageTeams(me) && <Button variant="ghost" size="icon-sm" aria-label={`Редактировать команду ${t.name}`} onClick={() => setTeamDialog({ open: true, team: t, departmentId: t.departmentId })}><Pencil /></Button>}
                            </li>
                          ))}
                        </ul>
                      )}
                    </div>
                  </CardContent>
                </Card>
              )
            })}
          </div>
        )}
      <DepartmentDialog state={deptDialog} onClose={() => setDeptDialog((s) => ({ ...s, open: false }))} />
      <TeamDialog state={teamDialog} onClose={() => setTeamDialog((s) => ({ ...s, open: false }))} />
    </>
  )
}

function Err({ msg }: { msg?: string }) { return msg ? <p role="alert" className="text-xs text-destructive">{msg}</p> : null }

const deptSchema = z.object({ name: z.string().trim().min(1, 'Введите название').max(150), description: z.string().max(2000).optional(), headUserId: z.string() })

function DepartmentDialog({ state, onClose }: { state: { open: boolean; dept: Department | null }; onClose: () => void }) {
  const invalidate = useInvalidateOrg()
  const heads = useEmployees({ role: 'DepartmentHead' as Role, pageSize: 100 }, state.open)
  const form = useForm<z.infer<typeof deptSchema>>({ resolver: zodResolver(deptSchema), defaultValues: { name: '', description: '', headUserId: '' } })
  useEffect(() => {
    if (state.open) form.reset({ name: state.dept?.name ?? '', description: state.dept?.description ?? '', headUserId: String(state.dept?.headUserId ?? '') })
  }, [state.open, state.dept]) // eslint-disable-line react-hooks/exhaustive-deps
  const save = useMutation({
    mutationFn: (v: z.infer<typeof deptSchema>) => org.saveDepartment(state.dept?.id ?? null, { name: v.name.trim(), description: v.description?.trim() || null, headUserId: v.headUserId ? Number(v.headUserId) : null }),
    onSuccess: async () => { toast.success(state.dept ? 'Отдел обновлён' : 'Отдел создан'); await invalidate(); onClose() },
  })
  return (
    <Dialog open={state.open} onOpenChange={(o) => !o && onClose()}>
      <DialogContent className="sm:max-w-md">
        <DialogHeader><DialogTitle>{state.dept ? 'Редактирование отдела' : 'Новый отдел'}</DialogTitle><DialogDescription>Руководителем можно назначить сотрудника с ролью «Руководитель отдела».</DialogDescription></DialogHeader>
        <form className="space-y-4" noValidate onSubmit={form.handleSubmit((v) => save.mutate(v))}>
          <div className="space-y-1.5"><Label htmlFor="d-name">Название *</Label><Input id="d-name" {...form.register('name')} /><Err msg={form.formState.errors.name?.message} /></div>
          <div className="space-y-1.5"><Label htmlFor="d-desc">Описание</Label><Textarea id="d-desc" rows={2} {...form.register('description')} /></div>
          <div className="space-y-1.5"><Label htmlFor="d-head">Руководитель</Label>
            <NativeSelect id="d-head" {...form.register('headUserId')}>
              <option value="">Не назначен</option>
              {(heads.data?.items ?? []).map((u) => <option key={u.id} value={u.id}>{u.fullName}</option>)}
            </NativeSelect></div>
          <DialogFooter><Button type="button" variant="outline" onClick={onClose}>Отмена</Button><Button type="submit" disabled={save.isPending}>{save.isPending ? 'Сохраняем…' : 'Сохранить'}</Button></DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  )
}

const teamSchema = z.object({ name: z.string().trim().min(1, 'Введите название').max(150), departmentId: z.string().min(1, 'Выберите отдел'), leadUserId: z.string() })

function TeamDialog({ state, onClose }: { state: { open: boolean; team: Team | null; departmentId: number | null }; onClose: () => void }) {
  const invalidate = useInvalidateOrg()
  const depts = useDepartments()
  const leads = useEmployees({ role: 'TeamLead' as Role, pageSize: 100 }, state.open)
  const form = useForm<z.infer<typeof teamSchema>>({ resolver: zodResolver(teamSchema), defaultValues: { name: '', departmentId: '', leadUserId: '' } })
  useEffect(() => {
    if (state.open) form.reset({ name: state.team?.name ?? '', departmentId: String(state.departmentId ?? ''), leadUserId: String(state.team?.leadUserId ?? '') })
  }, [state.open, state.team, state.departmentId]) // eslint-disable-line react-hooks/exhaustive-deps
  const save = useMutation({
    mutationFn: (v: z.infer<typeof teamSchema>) => org.saveTeam(state.team?.id ?? null, { name: v.name.trim(), departmentId: Number(v.departmentId), leadUserId: v.leadUserId ? Number(v.leadUserId) : null }),
    onSuccess: async () => { toast.success(state.team ? 'Команда обновлена' : 'Команда создана'); await invalidate(); onClose() },
  })
  return (
    <Dialog open={state.open} onOpenChange={(o) => !o && onClose()}>
      <DialogContent className="sm:max-w-md">
        <DialogHeader><DialogTitle>{state.team ? 'Редактирование команды' : 'Новая команда'}</DialogTitle><DialogDescription>Руководителем можно назначить сотрудника с ролью «Руководитель команды».</DialogDescription></DialogHeader>
        <form className="space-y-4" noValidate onSubmit={form.handleSubmit((v) => save.mutate(v))}>
          <div className="space-y-1.5"><Label htmlFor="t-name">Название *</Label><Input id="t-name" {...form.register('name')} /><Err msg={form.formState.errors.name?.message} /></div>
          <div className="space-y-1.5"><Label htmlFor="t-dept">Отдел *</Label>
            <NativeSelect id="t-dept" {...form.register('departmentId')}>
              <option value="">Выберите отдел…</option>
              {(depts.data ?? []).map((d) => <option key={d.id} value={d.id}>{d.name}</option>)}
            </NativeSelect><Err msg={form.formState.errors.departmentId?.message} /></div>
          <div className="space-y-1.5"><Label htmlFor="t-lead">Руководитель</Label>
            <NativeSelect id="t-lead" {...form.register('leadUserId')}>
              <option value="">Не назначен</option>
              {(leads.data?.items ?? []).map((u) => <option key={u.id} value={u.id}>{u.fullName}</option>)}
            </NativeSelect></div>
          <DialogFooter><Button type="button" variant="outline" onClick={onClose}>Отмена</Button><Button type="submit" disabled={save.isPending}>{save.isPending ? 'Сохраняем…' : 'Сохранить'}</Button></DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  )
}
