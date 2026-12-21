import { useState } from 'react'
import { useNavigate } from 'react-router-dom'
import { ArrowDown, ArrowUp, SearchX, UserPlus, Users } from 'lucide-react'
import type { Role } from '@/api/types'
import { useCurrentUser } from '@/auth/AuthContext'
import { can } from '@/auth/permissions'
import { Button } from '@/components/ui/button'
import { Card } from '@/components/ui/card'
import { NativeSelect } from '@/components/ui/native-select'
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '@/components/ui/table'
import { RoleBadge } from '@/components/common/Badges'
import { EmptyState, ErrorState, ListSkeleton } from '@/components/common/States'
import { PageHeader } from '@/components/common/PageHeader'
import { Pagination } from '@/components/common/Pagination'
import { SearchInput } from '@/components/common/SearchInput'
import { UserAvatar } from '@/components/common/UserAvatar'
import { EmployeeActions } from '@/components/organization/EmployeeActions'
import { InviteDialog } from '@/components/organization/EmployeeDialogs'
import { useDepartments, useEmployees, useTeams } from '@/hooks/queries'
import { useUrlState } from '@/hooks/useUrlState'
import { ROLE_LABELS, ROLES } from '@/lib/constants'

const KEYS = ['search', 'role', 'departmentId', 'sortBy', 'desc', 'page'] as const

export function EmployeesPage() {
  const me = useCurrentUser()
  const navigate = useNavigate()
  const [f, setF] = useUrlState(KEYS)
  const [invite, setInvite] = useState(false)
  const { data: depts = [] } = useDepartments()
  const { data: teams = [] } = useTeams()
  const q = useEmployees({
    search: f.search || undefined, role: (f.role || undefined) as Role | undefined,
    departmentId: f.departmentId ? Number(f.departmentId) : undefined,
    sortBy: f.sortBy || undefined, desc: f.desc === 'true', page: f.page ? Number(f.page) : 1, pageSize: 20,
  })
  const deptName = (id: number | null) => depts.find((d) => d.id === id)?.name
  const teamName = (id: number | null) => teams.find((t) => t.id === id)?.name
  const filtered = !!(f.search || f.role || f.departmentId)

  function sort(by: string) {
    const same = (f.sortBy || 'name') === by
    setF({ sortBy: by === 'name' ? null : by, desc: same && f.desc !== 'true' ? 'true' : null })
  }
  const activeSort = f.sortBy || 'name'
  const sortHead = (by: string, label: string) => (
    <button type="button" onClick={() => sort(by)} className="inline-flex items-center gap-1 font-medium hover:text-foreground">
      {label}
      {activeSort === by && (f.desc === 'true' ? <ArrowDown className="size-3.5" /> : <ArrowUp className="size-3.5" />)}
    </button>
  )

  return (
    <>
      <PageHeader title="Сотрудники" description="Все сотрудники вашей компании."
        actions={can.manageEmployees(me) ? <Button onClick={() => setInvite(true)}><UserPlus /> Пригласить</Button> : undefined} />
      <Card className="gap-0 overflow-hidden p-0">
        <div className="grid gap-2 border-b p-3 sm:grid-cols-[1fr_11rem_11rem] lg:grid-cols-[18rem_1fr_11rem_11rem]">
          <SearchInput value={f.search} onChange={(v) => setF({ search: v })} placeholder="Имя или email" />
          <span className="hidden lg:block" />
          <NativeSelect className="h-9" aria-label="Роль" value={f.role} onChange={(e) => setF({ role: e.target.value })}>
            <option value="">Все роли</option>
            {['SuperAdmin' as Role, ...ROLES].map((r) => <option key={r} value={r}>{ROLE_LABELS[r]}</option>)}
          </NativeSelect>
          <NativeSelect className="h-9" aria-label="Отдел" value={f.departmentId} onChange={(e) => setF({ departmentId: e.target.value })}>
            <option value="">Все отделы</option>
            {depts.map((d) => <option key={d.id} value={d.id}>{d.name}</option>)}
          </NativeSelect>
        </div>

        {q.isLoading ? <ListSkeleton />
          : q.isError ? <ErrorState error={q.error} onRetry={() => q.refetch()} />
          : q.data!.items.length === 0 ? (
            filtered ? <EmptyState icon={<SearchX className="size-6" />} title="Никого не найдено" description="Измените или сбросьте фильтры."
                action={<Button variant="outline" onClick={() => setF({ search: null, role: null, departmentId: null })}>Сбросить фильтры</Button>} />
              : <EmptyState icon={<Users className="size-6" />} title="Сотрудников пока нет" />
          ) : (
            <div className={q.isFetching ? 'opacity-60 transition-opacity' : 'transition-opacity'}>
              <Table>
                <TableHeader>
                  <TableRow>
                    <TableHead>{sortHead('name', 'Сотрудник')}</TableHead>
                    <TableHead>{sortHead('role', 'Роль')}</TableHead>
                    <TableHead className="hidden md:table-cell">Отдел / команда</TableHead>
                    <TableHead className="w-10"><span className="sr-only">Действия</span></TableHead>
                  </TableRow>
                </TableHeader>
                <TableBody>
                  {q.data!.items.map((u) => (
                    <TableRow key={u.id} className="cursor-pointer" onClick={() => navigate(`/employees/${u.id}`)}>
                      <TableCell>
                        <div className="flex items-center gap-3">
                          <UserAvatar name={u.fullName} />
                          <div className="min-w-0">
                            <p className="truncate text-sm font-medium">{u.fullName}{u.id === me.id && <span className="ml-1.5 text-xs font-normal text-muted-foreground">(вы)</span>}</p>
                            <p className="truncate text-xs text-muted-foreground">{u.email}</p>
                          </div>
                        </div>
                      </TableCell>
                      <TableCell>
                        <div className="flex flex-wrap items-center gap-1.5"><RoleBadge role={u.role} />{u.isBlocked && <span className="rounded-full bg-red-50 px-2 py-0.5 text-xs font-medium text-red-700">Заблокирован</span>}</div>
                      </TableCell>
                      <TableCell className="hidden text-sm text-muted-foreground md:table-cell">
                        {deptName(u.departmentId) ?? '—'}{teamName(u.teamId) ? ` · ${teamName(u.teamId)}` : ''}
                      </TableCell>
                      <TableCell onClick={(e) => e.stopPropagation()}><EmployeeActions user={u} /></TableCell>
                    </TableRow>
                  ))}
                </TableBody>
              </Table>
              <Pagination data={q.data!} onPage={(page) => setF({ page }, { keepPage: true })} />
            </div>
          )}
      </Card>
      <InviteDialog open={invite} onOpenChange={setInvite} />
    </>
  )
}
