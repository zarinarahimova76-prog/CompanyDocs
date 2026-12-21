import { initials } from '@/lib/format'
import { cn } from '@/lib/utils'

const COLORS = ['bg-indigo-100 text-indigo-700', 'bg-emerald-100 text-emerald-700', 'bg-amber-100 text-amber-800',
  'bg-rose-100 text-rose-700', 'bg-sky-100 text-sky-700', 'bg-violet-100 text-violet-700']

export function UserAvatar({ name, className }: { name: string; className?: string }) {
  const color = COLORS[[...name].reduce((a, c) => a + c.charCodeAt(0), 0) % COLORS.length]
  return (
    <span className={cn('inline-flex size-8 shrink-0 items-center justify-center rounded-full text-xs font-semibold', color, className)} aria-hidden>
      {initials(name)}
    </span>
  )
}
