import { Suspense, useState } from 'react'
import { Outlet } from 'react-router-dom'
import { Sheet, SheetContent, SheetTitle } from '@/components/ui/sheet'
import { Skeleton } from '@/components/ui/skeleton'
import { Header } from './Header'
import { Sidebar } from './Sidebar'

function PageFallback() {
  return <div className="space-y-4" role="status" aria-label="Загрузка"><Skeleton className="h-8 w-56" /><Skeleton className="h-64 w-full" /></div>
}

export function AppShell() {
  const [open, setOpen] = useState(false)
  return (
    <div className="min-h-svh">
      <aside className="fixed inset-y-0 left-0 z-40 hidden w-64 border-r lg:block"><Sidebar /></aside>
      <Sheet open={open} onOpenChange={setOpen}>
        <SheetContent side="left" showCloseButton={false} className="w-72 gap-0 p-0 sm:max-w-72">
          <SheetTitle className="sr-only">Навигация</SheetTitle>
          <Sidebar onNavigate={() => setOpen(false)} />
        </SheetContent>
      </Sheet>
      <div className="lg:pl-64">
        <Header onMenu={() => setOpen(true)} />
        <main className="mx-auto w-full max-w-6xl px-4 py-6 sm:px-6 sm:py-8"><Suspense fallback={<PageFallback />}><Outlet /></Suspense></main>
      </div>
    </div>
  )
}
