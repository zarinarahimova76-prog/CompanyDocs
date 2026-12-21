import { useState } from 'react'
import { useNavigate } from 'react-router-dom'
import { LogOut, Menu, UserCircle } from 'lucide-react'
import { toast } from 'sonner'
import { useAuth, useCurrentUser } from '@/auth/AuthContext'
import { can } from '@/auth/permissions'
import { Button } from '@/components/ui/button'
import { DropdownMenu, DropdownMenuContent, DropdownMenuItem, DropdownMenuLabel, DropdownMenuSeparator, DropdownMenuTrigger } from '@/components/ui/dropdown-menu'
import { Input } from '@/components/ui/input'
import { UserAvatar } from '@/components/common/UserAvatar'
import { ROLE_LABELS } from '@/lib/constants'
import { Search } from 'lucide-react'

export function Header({ onMenu }: { onMenu: () => void }) {
  const user = useCurrentUser()
  const { logout } = useAuth()
  const navigate = useNavigate()
  const [query, setQuery] = useState('')

  function submitSearch(e: React.FormEvent) {
    e.preventDefault()
    const q = query.trim()
    navigate(q ? `/documents/received?search=${encodeURIComponent(q)}` : '/documents/received')
  }

  async function doLogout() {
    await logout()
    toast.success('Вы вышли из системы')
    navigate('/login', { replace: true })
  }

  return (
    <header className="sticky top-0 z-30 flex h-14 items-center gap-3 border-b bg-background/85 px-4 backdrop-blur sm:px-6">
      <Button variant="ghost" size="icon" className="lg:hidden" onClick={onMenu} aria-label="Открыть меню"><Menu /></Button>

      {can.useDocuments(user) && (
        <form onSubmit={submitSearch} className="relative hidden max-w-sm flex-1 sm:block" role="search">
          <Search className="pointer-events-none absolute top-1/2 left-2.5 size-4 -translate-y-1/2 text-muted-foreground" />
          <Input value={query} onChange={(e) => setQuery(e.target.value)} placeholder="Поиск по входящим документам" className="h-9 bg-muted/50 pl-8" aria-label="Поиск по входящим документам" />
        </form>
      )}
      <div className="flex-1" />

      <DropdownMenu>
        <DropdownMenuTrigger className="flex items-center gap-2.5 rounded-lg p-1 pr-2 text-left outline-none hover:bg-muted focus-visible:ring-3 focus-visible:ring-ring/50" aria-label="Меню пользователя">
          <UserAvatar name={user.fullName} />
          <span className="hidden min-w-0 md:block">
            <span className="block max-w-44 truncate text-sm leading-tight font-medium">{user.fullName}</span>
            <span className="block text-xs leading-tight text-muted-foreground">{ROLE_LABELS[user.role]}</span>
          </span>
        </DropdownMenuTrigger>
        <DropdownMenuContent align="end" className="w-60">
          <DropdownMenuLabel className="space-y-0.5">
            <span className="block truncate text-sm font-medium text-foreground">{user.fullName}</span>
            <span className="block truncate text-xs font-normal text-muted-foreground">{user.email}</span>
          </DropdownMenuLabel>
          <DropdownMenuSeparator />
          <DropdownMenuItem onClick={() => navigate('/profile')}><UserCircle /> Профиль</DropdownMenuItem>
          <DropdownMenuItem variant="destructive" onClick={doLogout}><LogOut /> Выйти</DropdownMenuItem>
        </DropdownMenuContent>
      </DropdownMenu>
    </header>
  )
}
