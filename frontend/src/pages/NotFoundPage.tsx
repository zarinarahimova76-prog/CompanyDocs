import { Link } from 'react-router-dom'
import { SearchX } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { EmptyState } from '@/components/common/States'

export function NotFoundPage() {
  return <EmptyState className="py-24" icon={<SearchX className="size-6" />} title="Страница не найдена" description="Такого адреса нет или он больше недоступен."
    action={<Link to="/"><Button>На главную</Button></Link>} />
}
