import type { DistributionType, Role, User } from '@/api/types'
import { ROLE_RANK } from '@/lib/constants'

/**
 * Подсказки для интерфейса (что показывать). Они НЕ заменяют проверку на сервере: любое действие
 * всё равно проверяется бэкендом, а отказ (403/404) показывается пользователю как есть.
 */
const MANAGEMENT: Role[] = ['SuperAdmin', 'Director', 'DeputyDirector']

export const can = {
  /** SuperAdmin по дизайну не работает с документами. */
  useDocuments: (u: User) => u.role !== 'SuperAdmin',
  manageEmployees: (u: User) => [...MANAGEMENT, 'HRManager'].includes(u.role),
  manageDepartments: (u: User) => MANAGEMENT.includes(u.role),
  manageTeams: (u: User) => [...MANAGEMENT, 'DepartmentHead'].includes(u.role),
  editCompany: (u: User) => u.role === 'Director' || u.role === 'SuperAdmin',
  createCompany: (u: User) => u.role === 'SuperAdmin',
  /** Назначать и управлять можно только теми, кто строго ниже по рангу (и не собой). */
  manageUser: (actor: User, target: User) => actor.id !== target.id && ROLE_RANK[actor.role] > ROLE_RANK[target.role],
}

export function assignableRoles(actor: User): Role[] {
  return (Object.keys(ROLE_RANK) as Role[]).filter((r) => r !== 'SuperAdmin' && ROLE_RANK[r] < ROLE_RANK[actor.role])
}

/** Какие способы распространения предлагать роли (зеркало DistributionPolicy; итоговое решение за сервером). */
export function distributionOptions(role: Role): DistributionType[] {
  const all: DistributionType[] = ['SelectedUsers', 'SelectedRoles']
  if (['Director', 'DeputyDirector', 'HRManager', 'DepartmentHead'].includes(role)) all.push('Department')
  if (['Director', 'DeputyDirector', 'DepartmentHead', 'TeamLead'].includes(role)) all.push('Team')
  if (['Director', 'DeputyDirector', 'HRManager', 'DepartmentHead'].includes(role)) all.push('EntireCompany')
  return all
}
