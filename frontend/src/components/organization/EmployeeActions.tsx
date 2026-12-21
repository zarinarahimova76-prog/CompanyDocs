import { useState } from 'react'
import { MoreHorizontal, Pencil, ShieldCheck, ShieldAlert, UserX } from 'lucide-react'
import { toast } from 'sonner'
import type { User } from '@/api/types'
import { useCurrentUser } from '@/auth/AuthContext'
import { can } from '@/auth/permissions'
import { Button } from '@/components/ui/button'
import { DropdownMenu, DropdownMenuContent, DropdownMenuItem, DropdownMenuSeparator, DropdownMenuTrigger } from '@/components/ui/dropdown-menu'
import { ConfirmDialog } from '@/components/common/ConfirmDialog'
import { useDismiss, useSetBlocked } from '@/hooks/queries'
import { ChangeRoleDialog, EditEmployeeDialog } from './EmployeeDialogs'

/** Меню действий над сотрудником. Показывается, только если роль выше целевой; окончательно решает сервер. */
export function EmployeeActions({ user, onDismissed }: { user: User; onDismissed?: () => void }) {
  const me = useCurrentUser()
  const [edit, setEdit] = useState(false)
  const [role, setRole] = useState(false)
  const [block, setBlock] = useState(false)
  const [dismiss, setDismiss] = useState(false)
  const setBlocked = useSetBlocked()
  const dismissM = useDismiss()
  if (!can.manageEmployees(me) || !can.manageUser(me, user)) return null

  return (
    <>
      <DropdownMenu>
        <DropdownMenuTrigger render={<Button variant="ghost" size="icon-sm" aria-label={`Действия: ${user.fullName}`} onClick={(e) => e.stopPropagation()} />}>
          <MoreHorizontal />
        </DropdownMenuTrigger>
        <DropdownMenuContent align="end" className="w-52">
          <DropdownMenuItem onClick={() => setEdit(true)}><Pencil /> Редактировать</DropdownMenuItem>
          <DropdownMenuItem onClick={() => setRole(true)}><ShieldCheck /> Сменить роль</DropdownMenuItem>
          <DropdownMenuItem onClick={() => setBlock(true)}>{user.isBlocked ? <><ShieldCheck /> Разблокировать</> : <><ShieldAlert /> Заблокировать</>}</DropdownMenuItem>
          <DropdownMenuSeparator />
          <DropdownMenuItem variant="destructive" onClick={() => setDismiss(true)}><UserX /> Уволить</DropdownMenuItem>
        </DropdownMenuContent>
      </DropdownMenu>

      <EditEmployeeDialog user={user} open={edit} onOpenChange={setEdit} />
      <ChangeRoleDialog user={user} open={role} onOpenChange={setRole} />
      <ConfirmDialog open={block} onOpenChange={setBlock} pending={setBlocked.isPending} destructive={!user.isBlocked}
        title={user.isBlocked ? 'Разблокировать сотрудника?' : 'Заблокировать сотрудника?'}
        confirmLabel={user.isBlocked ? 'Разблокировать' : 'Заблокировать'}
        description={user.isBlocked ? `${user.fullName} снова сможет входить в систему.` : `${user.fullName} не сможет войти, текущие сеансы закроются. Документы и история сохранятся.`}
        onConfirm={() => setBlocked.mutate({ id: user.id, blocked: !user.isBlocked }, { onSuccess: () => { toast.success(user.isBlocked ? 'Сотрудник разблокирован' : 'Сотрудник заблокирован'); setBlock(false) } })} />
      <ConfirmDialog open={dismiss} onOpenChange={setDismiss} pending={dismissM.isPending} destructive title="Уволить сотрудника?" confirmLabel="Уволить"
        description={<>{user.fullName} будет заблокирован и снят с отдела и команды. Отправленные и полученные им документы и журнал сохранятся.</>}
        onConfirm={() => dismissM.mutate(user.id, { onSuccess: () => { toast.success('Сотрудник уволен'); setDismiss(false); onDismissed?.() } })} />
      
    </>
  )
}
