import { useState } from 'react'
import { Navigate, useLocation, useNavigate } from 'react-router-dom'
import { useForm } from 'react-hook-form'
import { zodResolver } from '@hookform/resolvers/zod'
import { z } from 'zod'
import { AlertCircle, FileText, Loader2, ShieldCheck, Users, History } from 'lucide-react'
import { toast } from 'sonner'
import { ApiError } from '@/api/errors'
import { useAuth } from '@/auth/AuthContext'
import { FullPageLoader } from '@/auth/ProtectedRoute'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'

const schema = z.object({
  email: z.string().min(1, 'Введите email').email('Некорректный email'),
  password: z.string().min(1, 'Введите пароль'),
})
type Values = z.infer<typeof schema>

export function LoginPage() {
  const { status, login, expired } = useAuth()
  const navigate = useNavigate()
  const location = useLocation()
  const from = (location.state as { from?: string } | null)?.from ?? '/'
  const [error, setError] = useState<string | null>(null)
  const form = useForm<Values>({ resolver: zodResolver(schema), defaultValues: { email: '', password: '' } })

  if (status === 'loading') return <FullPageLoader />
  if (status === 'authenticated') return <Navigate to={from} replace />

  async function onSubmit(values: Values) {
    setError(null)
    try {
      const user = await login(values.email.trim(), values.password)
      toast.success(`Добро пожаловать, ${user.fullName.split(' ')[1] ?? user.fullName}`)
      navigate(from, { replace: true })
    } catch (e) {
      const err = e instanceof ApiError ? e : null
      setError(
        err?.status === 429 ? 'Слишком много попыток входа. Подождите минуту и повторите.'
        : err?.status === 401 ? 'Неверный email или пароль.'
        : err?.status === 403 ? 'Учётная запись заблокирована. Обратитесь к администратору.'
        : err?.message ?? 'Не удалось войти.',
      )
    }
  }

  return (
    <div className="grid min-h-svh lg:grid-cols-[1.05fr_1fr]">
      <div className="relative hidden overflow-hidden bg-gradient-to-br from-indigo-600 via-indigo-700 to-violet-800 p-12 text-white lg:flex lg:flex-col lg:justify-between">
        <div className="flex items-center gap-2.5">
          <span className="flex size-9 items-center justify-center rounded-lg bg-white/15"><FileText className="size-5" /></span>
          <span className="text-lg font-semibold tracking-tight">CompanyDocs</span>
        </div>
        <div className="max-w-md space-y-8">
          <h2 className="text-4xl leading-tight font-semibold tracking-tight">Документооборот компании под вашим контролем</h2>
          <ul className="space-y-5 text-indigo-100">
            <li className="flex gap-3"><ShieldCheck className="mt-0.5 size-5 shrink-0" /><span>Документ видят только те, кому его отправили. Роль сама по себе доступа не даёт.</span></li>
            <li className="flex gap-3"><Users className="mt-0.5 size-5 shrink-0" /><span>Отправка сотрудникам, отделам, командам и всей компании по правам вашей роли.</span></li>
            <li className="flex gap-3"><History className="mt-0.5 size-5 shrink-0" /><span>Журнал показывает, кто открыл, скачал и подтвердил документ.</span></li>
          </ul>
        </div>
        <p className="text-sm text-indigo-200">Внутренняя система компании</p>
        <div className="pointer-events-none absolute -right-24 -bottom-24 size-96 rounded-full bg-white/5" />
      </div>

      <div className="flex items-center justify-center p-6 sm:p-10">
        <div className="w-full max-w-sm">
          <div className="mb-8 flex items-center gap-2.5 lg:hidden">
            <span className="flex size-9 items-center justify-center rounded-lg bg-primary text-primary-foreground"><FileText className="size-5" /></span>
            <span className="text-lg font-semibold tracking-tight">CompanyDocs</span>
          </div>
          <h1 className="text-2xl font-semibold tracking-tight">Вход в систему</h1>
          <p className="mt-1.5 text-sm text-muted-foreground">Введите рабочую почту и пароль.</p>

          {expired && !error && (
            <div role="status" className="mt-5 flex gap-2 rounded-lg border border-amber-200 bg-amber-50 p-3 text-sm text-amber-800">
              <AlertCircle className="mt-0.5 size-4 shrink-0" /> Сессия истекла. Войдите снова.
            </div>
          )}
          {error && (
            <div role="alert" className="mt-5 flex gap-2 rounded-lg border border-red-200 bg-red-50 p-3 text-sm text-red-700">
              <AlertCircle className="mt-0.5 size-4 shrink-0" /> {error}
            </div>
          )}

          <form onSubmit={form.handleSubmit(onSubmit)} className="mt-6 space-y-4" noValidate>
            <div className="space-y-1.5">
              <Label htmlFor="email">Email</Label>
              <Input id="email" type="email" autoComplete="username" autoFocus placeholder="name@company.com" className="h-10"
                aria-invalid={!!form.formState.errors.email} {...form.register('email')} />
              {form.formState.errors.email && <p className="text-xs text-destructive">{form.formState.errors.email.message}</p>}
            </div>
            <div className="space-y-1.5">
              <Label htmlFor="password">Пароль</Label>
              <Input id="password" type="password" autoComplete="current-password" className="h-10"
                aria-invalid={!!form.formState.errors.password} {...form.register('password')} />
              {form.formState.errors.password && <p className="text-xs text-destructive">{form.formState.errors.password.message}</p>}
            </div>
            <Button type="submit" size="lg" className="h-10 w-full" disabled={form.formState.isSubmitting}>
              {form.formState.isSubmitting ? <><Loader2 className="animate-spin" /> Входим…</> : 'Войти'}
            </Button>
          </form>
          <p className="mt-6 text-center text-xs text-muted-foreground">Нет доступа? Обратитесь к директору или HR-менеджеру: они выдадут приглашение.</p>
        </div>
      </div>
    </div>
  )
}
