import { useState } from 'react'
import { Link, useNavigate, useSearchParams } from 'react-router-dom'
import { useForm } from 'react-hook-form'
import { zodResolver } from '@hookform/resolvers/zod'
import { z } from 'zod'
import axios from 'axios'
import { AlertCircle, FileText, Loader2 } from 'lucide-react'
import { toast } from 'sonner'
import { toApiError } from '@/api/errors'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'

const schema = z.object({
  token: z.string().trim().min(1, 'Вставьте токен приглашения'),
  fullName: z.string().trim().min(2, 'Минимум 2 символа').max(150),
  password: z.string().min(10, 'Не короче 10 символов').regex(/[a-zа-я]/, 'Нужна строчная буква').regex(/[A-ZА-Я]/, 'Нужна заглавная буква').regex(/\d/, 'Нужна цифра'),
  confirm: z.string(),
}).refine((v) => v.password === v.confirm, { path: ['confirm'], message: 'Пароли не совпадают' })
type Values = z.infer<typeof schema>

/** Завершение регистрации по приглашению: POST /api/auth/accept-invitation. */
export function AcceptInvitationPage() {
  const [params] = useSearchParams()
  const navigate = useNavigate()
  const [error, setError] = useState<string | null>(null)
  const form = useForm<Values>({ resolver: zodResolver(schema), defaultValues: { token: params.get('token') ?? '', fullName: '', password: '', confirm: '' } })
  const e = form.formState.errors

  async function onSubmit(v: Values) {
    setError(null)
    try {
      await axios.post(`${import.meta.env.VITE_API_BASE_URL ?? '/api'}/auth/accept-invitation`, { token: v.token.trim(), fullName: v.fullName.trim(), password: v.password })
      toast.success('Регистрация завершена', { description: 'Теперь можно войти.' })
      navigate('/login', { replace: true })
    } catch (err) {
      const api = await toApiError(err)
      setError(api.status === 429 ? 'Слишком много попыток. Подождите минуту.' : api.message)
    }
  }

  const field = (name: keyof Values, label: string, type = 'text', auto?: string) => (
    <div className="space-y-1.5">
      <Label htmlFor={name}>{label}</Label>
      <Input id={name} type={type} autoComplete={auto} className="h-10" aria-invalid={!!e[name]} {...form.register(name)} />
      {e[name] && <p role="alert" className="text-xs text-destructive">{e[name]!.message}</p>}
    </div>
  )

  return (
    <div className="flex min-h-svh items-center justify-center p-6">
      <div className="w-full max-w-sm">
        <div className="mb-8 flex items-center gap-2.5">
          <span className="flex size-9 items-center justify-center rounded-lg bg-primary text-primary-foreground"><FileText className="size-5" /></span>
          <span className="text-lg font-semibold tracking-tight">CompanyDocs</span>
        </div>
        <h1 className="text-2xl font-semibold tracking-tight">Принять приглашение</h1>
        <p className="mt-1.5 text-sm text-muted-foreground">Укажите имя и задайте пароль: роль и отдел уже назначены в приглашении.</p>
        {error && <div role="alert" className="mt-5 flex gap-2 rounded-lg border border-red-200 bg-red-50 p-3 text-sm text-red-700"><AlertCircle className="mt-0.5 size-4 shrink-0" /> {error}</div>}
        <form onSubmit={form.handleSubmit(onSubmit)} className="mt-6 space-y-4" noValidate>
          {field('token', 'Токен приглашения')}
          {field('fullName', 'Фамилия Имя Отчество', 'text', 'name')}
          {field('password', 'Пароль', 'password', 'new-password')}
          {field('confirm', 'Повторите пароль', 'password', 'new-password')}
          <p className="text-xs text-muted-foreground">Пароль: минимум 10 символов, строчные и заглавные буквы, цифра.</p>
          <Button type="submit" size="lg" className="h-10 w-full" disabled={form.formState.isSubmitting}>
            {form.formState.isSubmitting ? <><Loader2 className="animate-spin" /> Сохраняем…</> : 'Завершить регистрацию'}
          </Button>
        </form>
        <p className="mt-6 text-center text-sm text-muted-foreground">Уже есть аккаунт? <Link to="/login" className="text-primary hover:underline">Войти</Link></p>
      </div>
    </div>
  )
}
