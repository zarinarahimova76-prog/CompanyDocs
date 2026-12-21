import { Link, useNavigate, useParams } from 'react-router-dom'
import { ArrowLeft, Briefcase, Building2, Mail, Users } from 'lucide-react'
import { Card, CardContent } from '@/components/ui/card'
import { Skeleton } from '@/components/ui/skeleton'
import { RoleBadge } from '@/components/common/Badges'
import { ErrorState } from '@/components/common/States'
import { UserAvatar } from '@/components/common/UserAvatar'
import { EmployeeActions } from '@/components/organization/EmployeeActions'
import { useDepartments, useEmployee, useTeams } from '@/hooks/queries'

export function EmployeePage() {
  const id = Number(useParams().id)
  const navigate = useNavigate()
  const q = useEmployee(Number.isInteger(id) ? id : null)
  const { data: depts = [] } = useDepartments()
  const { data: teams = [] } = useTeams()
  const u = q.data

  return (
    <>
      <Link to="/employees" className="mb-4 inline-flex items-center gap-1.5 text-sm text-muted-foreground hover:text-foreground"><ArrowLeft className="size-4" /> К сотрудникам</Link>
      {q.isLoading ? <Skeleton className="h-48 w-full" /> : q.isError || !u ? <ErrorState error={q.error ?? { status: 404 }} onRetry={() => q.refetch()} /> : (
        <Card>
          <CardContent className="space-y-6">
            <div className="flex flex-col gap-4 sm:flex-row sm:items-center">
              <UserAvatar name={u.fullName} className="size-16 text-xl" />
              <div className="min-w-0 flex-1">
                <h1 className="text-xl font-semibold tracking-tight">{u.fullName}</h1>
                <div className="mt-2 flex flex-wrap items-center gap-1.5">
                  <RoleBadge role={u.role} />
                  {u.isBlocked && <span className="rounded-full bg-red-50 px-2 py-0.5 text-xs font-medium text-red-700">Заблокирован</span>}
                </div>
              </div>
              <EmployeeActions user={u} onDismissed={() => navigate('/employees')} />
            </div>
            <dl className="grid gap-4 sm:grid-cols-2">
              <Info icon={Mail} label="Email">{u.email}</Info>
              <Info icon={Briefcase} label="Должность">{u.position ?? '—'}</Info>
              <Info icon={Building2} label="Отдел">{depts.find((d) => d.id === u.departmentId)?.name ?? '—'}</Info>
              <Info icon={Users} label="Команда">{teams.find((t) => t.id === u.teamId)?.name ?? '—'}</Info>
            </dl>
          </CardContent>
        </Card>
      )}
    </>
  )
}

function Info({ icon: Icon, label, children }: { icon: typeof Mail; label: string; children: React.ReactNode }) {
  return (
    <div className="flex items-start gap-3 rounded-lg border p-3">
      <Icon className="mt-0.5 size-4 text-muted-foreground" />
      <div className="min-w-0"><dt className="text-xs text-muted-foreground">{label}</dt><dd className="truncate text-sm font-medium">{children}</dd></div>
    </div>
  )
}
