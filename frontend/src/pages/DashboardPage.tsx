import { useState } from 'react'
import { Link } from 'react-router-dom'
import { ArrowRight, Building2, FileClock, Inbox, Network, ScrollText, Send, Upload, Users } from 'lucide-react'
import { useCurrentUser } from '@/auth/AuthContext'
import { can } from '@/auth/permissions'
import { Button } from '@/components/ui/button'
import { Card, CardAction, CardContent, CardHeader, CardTitle } from '@/components/ui/card'
import { Skeleton } from '@/components/ui/skeleton'
import { ActionBadge } from '@/components/common/Badges'
import { EmptyState, ErrorState } from '@/components/common/States'
import { PageHeader } from '@/components/common/PageHeader'
import { DocumentRow } from '@/components/documents/DocumentRow'
import { CreateCompanyDialog } from '@/components/organization/CreateCompanyDialog'
import { useAudit, useDepartments, useEmployees, useReceived, useSent } from '@/hooks/queries'
import { ROLE_LABELS } from '@/lib/constants'
import { formatRelative } from '@/lib/format'

function Stat({ label, value, icon: Icon, to, loading, tone }: {
  label: string; value?: number; icon: typeof Inbox; to: string; loading: boolean; tone: string
}) {
  return (
    <Link to={to} className="group block rounded-xl focus-visible:outline-none focus-visible:ring-3 focus-visible:ring-ring/50">
      <Card className="h-full transition-shadow group-hover:shadow-md">
        <CardContent className="flex items-center gap-4">
          <span className={`flex size-11 items-center justify-center rounded-xl ${tone}`}><Icon className="size-5" /></span>
          <div>
            <p className="text-sm text-muted-foreground">{label}</p>
            {loading ? <Skeleton className="mt-1 h-7 w-12" /> : <p className="text-2xl leading-tight font-semibold tabular-nums">{value ?? 0}</p>}
          </div>
        </CardContent>
      </Card>
    </Link>
  )
}

export function DashboardPage() {
  const user = useCurrentUser()
  const docs = can.useDocuments(user)
  const greeting = user.fullName.split(' ')[1] ?? user.fullName

  return (
    <>
      <PageHeader title={`Здравствуйте, ${greeting}`} description={`${ROLE_LABELS[user.role]}. Вот что происходит с документами.`}
        actions={docs ? <Link to="/documents/new"><Button><Upload /> Отправить документ</Button></Link> : <CompanyActions />} />
      {docs ? <DocumentsDashboard /> : <AdminDashboard />}
    </>
  )
}

function CompanyActions() {
  const user = useCurrentUser()
  const [open, setOpen] = useState(false)
  if (!can.createCompany(user)) return null
  return <><Button onClick={() => setOpen(true)}><Building2 /> Создать компанию</Button><CreateCompanyDialog open={open} onOpenChange={setOpen} /></>
}

function DocumentsDashboard() {
  const user = useCurrentUser()
  const received = useReceived({ pageSize: 5 })
  const unread = useReceived({ status: 'Sent', pageSize: 1 })
  const sent = useSent({ pageSize: 1 })
  const activity = useAudit({ pageSize: 6 })

  return (
    <div className="space-y-6">
      <div className="grid gap-4 sm:grid-cols-3">
        <Stat label="Входящие" value={received.data?.totalCount} loading={received.isLoading} icon={Inbox} to="/documents/received" tone="bg-indigo-50 text-indigo-600" />
        <Stat label="Не прочитано" value={unread.data?.totalCount} loading={unread.isLoading} icon={FileClock} to="/documents/received?status=Sent" tone="bg-amber-50 text-amber-600" />
        <Stat label="Отправлено" value={sent.data?.totalCount} loading={sent.isLoading} icon={Send} to="/documents/sent" tone="bg-emerald-50 text-emerald-600" />
      </div>

      <div className="grid gap-6 lg:grid-cols-[1.4fr_1fr]">
        <Card className="gap-0 overflow-hidden p-0">
          <CardHeader className="border-b py-4">
            <CardTitle>Последние входящие</CardTitle>
            <CardAction><Link to="/documents/received" className="inline-flex items-center gap-1 text-sm text-primary hover:underline">Все <ArrowRight className="size-3.5" /></Link></CardAction>
          </CardHeader>
          {received.isLoading ? <div className="space-y-3 p-4"><Skeleton className="h-12" /><Skeleton className="h-12" /><Skeleton className="h-12" /></div>
            : received.isError ? <ErrorState error={received.error} onRetry={() => received.refetch()} />
            : received.data!.items.length === 0 ? <EmptyState icon={<Inbox className="size-6" />} title="Пока пусто" description="Входящие документы появятся здесь." />
            : <div className="divide-y">{received.data!.items.map((d) => <DocumentRow key={d.id} doc={d} mode="received" />)}</div>}
        </Card>

        <div className="space-y-6">
          <Card>
            <CardHeader><CardTitle>Быстрые действия</CardTitle></CardHeader>
            <CardContent className="grid gap-2">
              <QuickLink to="/documents/new" icon={Upload} label="Отправить документ" />
              <QuickLink to="/documents/received?status=Sent" icon={FileClock} label="Непрочитанные" />
              <QuickLink to="/audit" icon={ScrollText} label="Журнал действий" />
              <QuickLink to="/employees" icon={Users} label={can.manageEmployees(user) ? 'Сотрудники и приглашения' : 'Сотрудники'} />
            </CardContent>
          </Card>

          <Card className="gap-0 p-0">
            <CardHeader className="border-b py-4"><CardTitle>Последние действия</CardTitle></CardHeader>
            {activity.isLoading ? <div className="space-y-3 p-4"><Skeleton className="h-10" /><Skeleton className="h-10" /></div>
              : activity.isError ? <ErrorState error={activity.error} onRetry={() => activity.refetch()} />
              : activity.data!.items.length === 0 ? <EmptyState className="py-8" title="Событий нет" description="Здесь появятся действия по документам, которые вы отправили." />
              : (
                <ul className="divide-y">
                  {activity.data!.items.map((e) => (
                    <li key={e.id} className="space-y-1 px-4 py-3">
                      <div className="flex items-center justify-between gap-2"><ActionBadge action={e.action} /><time className="text-xs text-muted-foreground">{formatRelative(e.occurredAt)}</time></div>
                      <p className="truncate text-sm"><span className="font-medium">{e.actorName}</span> · <Link to={`/documents/${e.documentId}`} className="text-muted-foreground hover:text-foreground hover:underline">{e.documentTitle}</Link></p>
                    </li>
                  ))}
                </ul>
              )}
          </Card>
        </div>
      </div>
    </div>
  )
}

function QuickLink({ to, icon: Icon, label }: { to: string; icon: typeof Inbox; label: string }) {
  return (
    <Link to={to} className="flex items-center gap-3 rounded-lg border px-3 py-2.5 text-sm font-medium transition-colors hover:bg-muted">
      <Icon className="size-4 text-muted-foreground" />{label}<ArrowRight className="ml-auto size-3.5 text-muted-foreground" />
    </Link>
  )
}

/** SuperAdmin не работает с документами: его рабочая область это структура и люди. */
function AdminDashboard() {
  const employees = useEmployees({ pageSize: 1 })
  const departments = useDepartments()
  return (
    <div className="space-y-6">
      <div className="grid gap-4 sm:grid-cols-2">
        <Stat label="Сотрудников" value={employees.data?.totalCount} loading={employees.isLoading} icon={Users} to="/employees" tone="bg-indigo-50 text-indigo-600" />
        <Stat label="Отделов" value={departments.data?.length} loading={departments.isLoading} icon={Network} to="/structure" tone="bg-emerald-50 text-emerald-600" />
      </div>
      <Card>
        <CardContent className="text-sm text-muted-foreground">
          Роль суперадминистратора предназначена для создания компаний и управления структурой. Она намеренно не даёт доступа к документам:
          документы видят только отправитель и выбранные им получатели.
        </CardContent>
      </Card>
    </div>
  )
}
