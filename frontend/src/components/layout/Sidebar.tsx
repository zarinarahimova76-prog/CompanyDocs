import { NavLink } from 'react-router-dom'
import {
  FileText, Inbox, LayoutDashboard, Network, ScrollText, Send, Upload, UserCircle, Users,
} from 'lucide-react'
import type { LucideIcon } from 'lucide-react'
import { useCurrentUser } from '@/auth/AuthContext'
import { can } from '@/auth/permissions'
import { useReceived } from '@/hooks/queries'
import { cn } from '@/lib/utils'
import { buttonVariants } from '@/components/ui/button'

interface Item { to: string; label: string; icon: LucideIcon; end?: boolean; badge?: number }

export function Sidebar({ onNavigate }: { onNavigate?: () => void }) {
  const user = useCurrentUser()
  const docs = can.useDocuments(user)
  // Количество непрочитанных = входящие со статусом «Новый»; считает сервер.
  const unread = useReceived({ status: 'Sent', pageSize: 1 }, docs)
  const unreadCount = docs ? unread.data?.totalCount ?? 0 : 0

  const main: Item[] = [{ to: '/', label: 'Главная', icon: LayoutDashboard, end: true }]
  if (docs) {
    main.push(
      { to: '/documents/received', label: 'Входящие', icon: Inbox, badge: unreadCount },
      { to: '/documents/sent', label: 'Отправленные', icon: Send },
    )
  }
  const org: Item[] = [
    { to: '/employees', label: 'Сотрудники', icon: Users },
    { to: '/structure', label: 'Отделы и команды', icon: Network },
  ]
  if (docs) org.push({ to: '/audit', label: 'Журнал действий', icon: ScrollText })

  return (
    <div className="flex h-full flex-col bg-sidebar">
      <div className="flex h-14 items-center gap-2.5 px-5">
        <span className="flex size-8 items-center justify-center rounded-lg bg-primary text-primary-foreground"><FileText className="size-4" /></span>
        <span className="text-[15px] font-semibold tracking-tight">CompanyDocs</span>
      </div>

      {docs && (
        <div className="px-3 pb-2">
          <NavLink to="/documents/new" onClick={onNavigate} className={cn(buttonVariants({ size: 'lg' }), 'w-full justify-center gap-2')}>
            <Upload className="size-4" /> Отправить документ
          </NavLink>
        </div>
      )}

      <nav className="flex-1 space-y-6 overflow-y-auto px-3 py-3" aria-label="Основное меню">
        <Group items={main} onNavigate={onNavigate} />
        <Group title="Организация" items={org} onNavigate={onNavigate} />
      </nav>

      <div className="border-t p-3">
        <Group items={[{ to: '/profile', label: 'Профиль', icon: UserCircle }]} onNavigate={onNavigate} />
      </div>
    </div>
  )
}

function Group({ title, items, onNavigate }: { title?: string; items: Item[]; onNavigate?: () => void }) {
  return (
    <div>
      {title && <p className="mb-1 px-2 text-[11px] font-medium tracking-wider text-muted-foreground uppercase">{title}</p>}
      <ul className="space-y-0.5">
        {items.map((it) => (
          <li key={it.to}>
            <NavLink
              to={it.to}
              end={it.end}
              onClick={onNavigate}
              className={({ isActive }) => cn(
                'flex items-center gap-2.5 rounded-lg px-2.5 py-2 text-sm font-medium text-muted-foreground transition-colors hover:bg-muted hover:text-foreground',
                isActive && 'bg-accent text-accent-foreground hover:bg-accent hover:text-accent-foreground',
              )}
            >
              <it.icon className="size-4" />
              <span className="flex-1">{it.label}</span>
              {!!it.badge && it.badge > 0 && (
                <span className="rounded-full bg-primary px-1.5 py-0.5 text-[11px] leading-none font-semibold text-primary-foreground">{it.badge > 99 ? '99+' : it.badge}</span>
              )}
            </NavLink>
          </li>
        ))}
      </ul>
    </div>
  )
}
