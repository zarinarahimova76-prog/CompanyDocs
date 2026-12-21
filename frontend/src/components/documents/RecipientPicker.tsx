import { useMemo, useState } from 'react'
import { Search, X } from 'lucide-react'
import type { DistributionType, RecipientSelection, Role, User } from '@/api/types'
import { useCurrentUser } from '@/auth/AuthContext'
import { distributionOptions } from '@/auth/permissions'
import { Checkbox } from '@/components/ui/checkbox'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'
import { NativeSelect } from '@/components/ui/native-select'
import { UserAvatar } from '@/components/common/UserAvatar'
import { EmptyState } from '@/components/common/States'
import { useDebounce } from '@/hooks/useDebounce'
import { useDepartments, useEmployees, useTeams } from '@/hooks/queries'
import { DISTRIBUTION_LABELS, ROLE_LABELS } from '@/lib/constants'
import { cn } from '@/lib/utils'

const HINTS: Record<DistributionType, string> = {
  SelectedUsers: 'Документ получат только выбранные сотрудники.',
  SelectedRoles: 'Получатели определяются в момент отправки: все сотрудники с выбранными ролями.',
  Department: 'Все сотрудники выбранного отдела на момент отправки.',
  Team: 'Все участники выбранной команды на момент отправки.',
  EntireCompany: 'Все сотрудники компании на момент отправки. Для строго конфиденциальных документов недоступно.',
}

// Роли, которым можно адресовать документ. Какие из них разрешены именно вам, решает сервер.
const TARGET_ROLES: Role[] = ['Director', 'DeputyDirector', 'DepartmentHead', 'HRManager', 'TeamLead', 'Accountant', 'Employee']

export const emptySelection: RecipientSelection = { distribution: 'SelectedUsers', userIds: [], roles: [], departmentId: null, teamId: null }

/** Проверка выбора получателей перед отправкой (дублирует правила сервера для быстрой обратной связи). */
export function selectionError(s: RecipientSelection): string | null {
  switch (s.distribution) {
    case 'SelectedUsers': return s.userIds.length ? null : 'Выберите хотя бы одного сотрудника.'
    case 'SelectedRoles': return s.roles.length ? null : 'Выберите хотя бы одну роль.'
    case 'Department': return s.departmentId ? null : 'Выберите отдел.'
    case 'Team': return s.teamId ? null : 'Выберите команду.'
    default: return null
  }
}

export function RecipientPicker({ value, onChange, excludeUserIds = [], idPrefix = 'rp' }: {
  value: RecipientSelection
  onChange: (v: RecipientSelection) => void
  excludeUserIds?: number[]
  idPrefix?: string
}) {
  const me = useCurrentUser()
  const options = distributionOptions(me.role)
  const set = (patch: Partial<RecipientSelection>) => onChange({ ...value, ...patch })

  return (
    <div className="space-y-4">
      <div role="radiogroup" aria-label="Кому отправить" className="grid grid-cols-2 gap-2 sm:grid-cols-3">
        {options.map((d) => (
          <button
            key={d} type="button" role="radio" aria-checked={value.distribution === d}
            onClick={() => onChange({ ...emptySelection, distribution: d })}
            className={cn('rounded-lg border px-3 py-2 text-left text-sm font-medium transition-colors hover:bg-muted',
              value.distribution === d && 'border-primary bg-accent text-accent-foreground ring-1 ring-primary')}
          >
            {DISTRIBUTION_LABELS[d]}
          </button>
        ))}
      </div>
      <p className="text-xs text-muted-foreground">{HINTS[value.distribution]}</p>

      {value.distribution === 'SelectedUsers' && <UserSelect selected={value.userIds} onChange={(userIds) => set({ userIds })} exclude={[me.id, ...excludeUserIds]} />}

      {value.distribution === 'SelectedRoles' && (
        <fieldset className="grid gap-2 sm:grid-cols-2">
          <legend className="sr-only">Роли</legend>
          {TARGET_ROLES.map((r) => {
            const id = `${idPrefix}-role-${r}`
            return (
              <div key={r} className="flex items-center gap-2 rounded-lg border px-3 py-2">
                <Checkbox id={id} checked={value.roles.includes(r)}
                  onCheckedChange={(c) => set({ roles: c ? [...value.roles, r] : value.roles.filter((x) => x !== r) })} />
                <Label htmlFor={id} className="flex-1 cursor-pointer">{ROLE_LABELS[r]}</Label>
              </div>
            )
          })}
        </fieldset>
      )}

      {value.distribution === 'Department' && <DepartmentSelect value={value.departmentId} onChange={(departmentId) => set({ departmentId })} idPrefix={idPrefix} />}
      {value.distribution === 'Team' && <TeamSelect value={value.teamId} onChange={(teamId) => set({ teamId })} idPrefix={idPrefix} />}
    </div>
  )
}

function DepartmentSelect({ value, onChange, idPrefix }: { value: number | null; onChange: (id: number | null) => void; idPrefix: string }) {
  const { data = [] } = useDepartments()
  return (
    <div className="space-y-1.5">
      <Label htmlFor={`${idPrefix}-dept`}>Отдел</Label>
      <NativeSelect id={`${idPrefix}-dept`} value={value ?? ''} onChange={(e) => onChange(e.target.value ? Number(e.target.value) : null)}>
        <option value="">Выберите отдел…</option>
        {data.map((d) => <option key={d.id} value={d.id}>{d.name} · {d.employeeCount} сотр.</option>)}
      </NativeSelect>
    </div>
  )
}

function TeamSelect({ value, onChange, idPrefix }: { value: number | null; onChange: (id: number | null) => void; idPrefix: string }) {
  const { data: teams = [] } = useTeams()
  const { data: depts = [] } = useDepartments()
  const deptName = (id: number) => depts.find((d) => d.id === id)?.name ?? ''
  return (
    <div className="space-y-1.5">
      <Label htmlFor={`${idPrefix}-team`}>Команда</Label>
      <NativeSelect id={`${idPrefix}-team`} value={value ?? ''} onChange={(e) => onChange(e.target.value ? Number(e.target.value) : null)}>
        <option value="">Выберите команду…</option>
        {teams.map((t) => <option key={t.id} value={t.id}>{t.name} ({deptName(t.departmentId)}) · {t.employeeCount} сотр.</option>)}
      </NativeSelect>
    </div>
  )
}

function UserSelect({ selected, onChange, exclude }: { selected: number[]; onChange: (ids: number[]) => void; exclude: number[] }) {
  const [search, setSearch] = useState('')
  const [departmentId, setDepartmentId] = useState('')
  const debounced = useDebounce(search)
  const { data: depts = [] } = useDepartments()
  const list = useEmployees({ search: debounced || undefined, departmentId: departmentId ? Number(departmentId) : undefined, pageSize: 30, sortBy: 'name', desc: false })
  // Имена выбранных сотрудников запоминаем: при смене поиска они пропадают из списка, но остаются выбранными.
  const [known, setKnown] = useState<Record<number, User>>({})
  const items = useMemo(() => (list.data?.items ?? []).filter((u) => !exclude.includes(u.id) && !u.isBlocked), [list.data, exclude])

  function toggle(u: User) {
    setKnown((k) => ({ ...k, [u.id]: u }))
    onChange(selected.includes(u.id) ? selected.filter((id) => id !== u.id) : [...selected, u.id])
  }

  return (
    <div className="space-y-3">
      {selected.length > 0 && (
        <div className="flex flex-wrap gap-1.5" aria-label="Выбранные получатели">
          {selected.map((id) => (
            <span key={id} className="inline-flex items-center gap-1 rounded-full bg-accent py-0.5 pr-1 pl-2.5 text-xs font-medium text-accent-foreground">
              {known[id]?.fullName ?? `Сотрудник #${id}`}
              <button type="button" onClick={() => onChange(selected.filter((x) => x !== id))} className="rounded-full p-0.5 hover:bg-primary/10" aria-label="Убрать получателя">
                <X className="size-3" />
              </button>
            </span>
          ))}
        </div>
      )}
      <div className="grid gap-2 sm:grid-cols-[1fr_12rem]">
        <div className="relative">
          <Search className="pointer-events-none absolute top-1/2 left-2.5 size-4 -translate-y-1/2 text-muted-foreground" />
          <Input value={search} onChange={(e) => setSearch(e.target.value)} placeholder="Поиск по имени или email" className="h-9 pl-8" aria-label="Поиск сотрудников" />
        </div>
        <NativeSelect value={departmentId} onChange={(e) => setDepartmentId(e.target.value)} aria-label="Отдел" className="h-9">
          <option value="">Все отделы</option>
          {depts.map((d) => <option key={d.id} value={d.id}>{d.name}</option>)}
        </NativeSelect>
      </div>
      <div className="max-h-64 overflow-y-auto rounded-lg border">
        {list.isLoading ? <p className="p-4 text-sm text-muted-foreground">Загрузка…</p>
          : items.length === 0 ? <EmptyState className="py-8" title="Никого не найдено" description="Измените запрос или отдел." />
          : (
            <ul className="divide-y">
              {items.map((u) => {
                const id = `pick-${u.id}`
                return (
                  <li key={u.id}>
                    <label htmlFor={id} className="flex cursor-pointer items-center gap-3 px-3 py-2 hover:bg-muted/50">
                      <Checkbox id={id} checked={selected.includes(u.id)} onCheckedChange={() => toggle(u)} />
                      <UserAvatar name={u.fullName} />
                      <span className="min-w-0 flex-1">
                        <span className="block truncate text-sm font-medium">{u.fullName}</span>
                        <span className="block truncate text-xs text-muted-foreground">{ROLE_LABELS[u.role]}{u.position ? ` · ${u.position}` : ''}</span>
                      </span>
                    </label>
                  </li>
                )
              })}
            </ul>
          )}
      </div>
      {(list.data?.totalCount ?? 0) > 30 && <p className="text-xs text-muted-foreground">Показаны первые 30 из {list.data!.totalCount}. Уточните поиск.</p>}
    </div>
  )
}
