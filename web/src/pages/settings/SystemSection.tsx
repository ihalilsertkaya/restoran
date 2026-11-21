import { CircleCheck, CircleX, RefreshCw, TriangleAlert } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { Card } from '@/components/ui/card'
import { useSystemStatus } from '../../api/queries'
import type { StatusCheck } from '../../api/types'

const STATE = {
  Ok: { icon: CircleCheck, color: 'text-green-600', label: 'Çalışıyor' },
  Warning: { icon: TriangleAlert, color: 'text-amber-500', label: 'Ayarlanmamış' },
  Error: { icon: CircleX, color: 'text-red-600', label: 'Hata' },
} as const

/** Sistem ön kontrolü: her satır ✔ / ! / ✘ ve ne olduğunu söyleyen bir açıklama. */
export default function SystemSection() {
  const status = useSystemStatus()
  const checks = status.data ?? []
  const errors = checks.filter((c) => c.state === 'Error').length

  return (
    <div className="flex flex-col gap-3">
      <div className="flex items-center justify-between gap-3">
        <p className="text-sm text-muted-foreground">
          {status.isPending
            ? 'Kontrol ediliyor…'
            : errors > 0
              ? `${errors} sorun var. Kırmızı satırları düzeltin.`
              : 'Her şey yolunda.'}
        </p>
        <Button variant="outline" className="h-11 px-4" onClick={() => status.refetch()} disabled={status.isFetching}>
          <RefreshCw className={status.isFetching ? 'animate-spin' : ''} /> Yeniden kontrol et
        </Button>
      </div>
      <Card className="gap-0 divide-y overflow-hidden py-0">
        {checks.map((check) => (
          <CheckRow key={check.id} check={check} />
        ))}
      </Card>
    </div>
  )
}

function CheckRow({ check }: { check: StatusCheck }) {
  const { icon: Icon, color, label } = STATE[check.state]
  return (
    <div className="flex items-start gap-3 px-4 py-3">
      <Icon className={`mt-0.5 size-5 shrink-0 ${color}`} aria-label={label} />
      <div className="min-w-0 flex-1">
        <p className="font-medium">{check.title}</p>
        <p className="break-words text-sm text-muted-foreground">{check.detail}</p>
      </div>
    </div>
  )
}
