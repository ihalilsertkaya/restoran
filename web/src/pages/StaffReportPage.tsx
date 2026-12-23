import { useState } from 'react'
import { Button } from '@/components/ui/button'
import { Card } from '@/components/ui/card'
import { Input } from '@/components/ui/input'
import { Skeleton } from '@/components/ui/skeleton'
import { cn } from '@/lib/utils'
import { useStaffReport } from '../api/queries'
import type { StaffRow } from '../api/types'
import { formatMoney, toDateInput } from '../format'

type Period = 'today' | 'yesterday' | 'week' | 'month' | 'custom'

const PERIODS: { value: Period; label: string }[] = [
  { value: 'today', label: 'Bugün' },
  { value: 'yesterday', label: 'Dün' },
  { value: 'week', label: 'Bu hafta' },
  { value: 'month', label: 'Bu ay' },
  { value: 'custom', label: 'Tarih seç' },
]

function periodRange(period: Exclude<Period, 'custom'>, now: Date): [string, string] {
  const y = now.getFullYear()
  const m = now.getMonth()
  const d = now.getDate()
  const date = (day: number) => toDateInput(new Date(y, m, day))
  switch (period) {
    case 'today':
      return [date(d), date(d)]
    case 'yesterday':
      return [date(d - 1), date(d - 1)]
    case 'week':
      return [date(d - ((now.getDay() + 6) % 7)), date(d)]
    case 'month':
      return [date(1), date(d)]
  }
}

/** Personel raporu: kim ne kadar sattı, tahsil etti, çıkardı / iptal etti. */
export default function StaffReportPage() {
  const [now] = useState(() => new Date())
  const today = toDateInput(now)
  const [period, setPeriod] = useState<Period>('today')
  const [custom, setCustom] = useState<[string, string]>(() => periodRange('week', now))
  const [from, to] = period === 'custom' ? custom : periodRange(period, now)
  const report = useStaffReport(from, to)

  return (
    <div className="mx-auto flex max-w-5xl flex-col gap-4">
      <h1 className="text-xl font-semibold">Personel</h1>
      <div className="flex flex-wrap gap-2">
        {PERIODS.map((p) => (
          <Button key={p.value} variant={period === p.value ? 'default' : 'secondary'} className="h-10" onClick={() => setPeriod(p.value)}>
            {p.label}
          </Button>
        ))}
      </div>
      {period === 'custom' && (
        <div className="flex flex-wrap items-center gap-2">
          <Input type="date" className="h-10 w-auto" aria-label="Başlangıç" value={custom[0]} max={today} onChange={(e) => e.target.value && setCustom([e.target.value, custom[1]])} />
          <span className="text-muted-foreground">–</span>
          <Input
            type="date"
            className="h-10 w-auto"
            aria-label="Bitiş"
            value={custom[1]}
            min={custom[0]}
            max={today}
            onChange={(e) => e.target.value && setCustom([custom[0], e.target.value])}
          />
        </div>
      )}
      <p className="text-sm text-muted-foreground">
        "Satış" personelin adisyona eklediği ürünlerin tutarıdır; "tahsilat" aldığı ödemelerdir. Bu rapor bu sürümle birlikte tutulmaya başlandı.
      </p>

      {report.isPending && <Skeleton className="h-48 rounded-xl" />}
      {report.isError && <p className="text-destructive">Rapor alınamadı: {report.error.message}</p>}
      {report.data && report.data.length === 0 && (
        <p className="rounded-xl border border-dashed p-8 text-center text-muted-foreground">Bu dönemde hareket yok.</p>
      )}
      {report.data && report.data.length > 0 && (
        <div className={cn('grid gap-3 md:grid-cols-2', report.isPlaceholderData && 'opacity-60')}>
          {report.data.map((r) => (
            <StaffCard key={r.user} row={r} />
          ))}
        </div>
      )}
    </div>
  )
}

function StaffCard({ row: r }: { row: StaffRow }) {
  const lines: [string, string, boolean?][] = [
    ['Açtığı adisyon', String(r.ordersOpened)],
    ['Satış (eklediği ürün)', `${r.itemsAdded} adet · ${formatMoney(r.addedAmount)}`],
    ['Tahsilat', `${r.paymentCount} ödeme · ${formatMoney(r.paymentTotal)}`],
    ['Çıkardığı ürün', `${r.itemsRemoved} adet · ${formatMoney(r.removedAmount)}`, r.itemsRemoved > 0],
    ['İptal ettiği ürün', `${r.itemsCancelled} adet · ${formatMoney(r.cancelledAmount)}`, r.itemsCancelled > 0],
    ['İptal ettiği adisyon', `${r.ordersCancelled} · ${formatMoney(r.ordersCancelledAmount)}`, r.ordersCancelled > 0],
    ['İkram', formatMoney(r.complimentaryAmount)],
    ['Satış düzeltmesi', String(r.corrections), r.corrections > 0],
  ]
  return (
    <Card className="gap-3 p-4">
      <div className="flex items-baseline justify-between gap-2">
        <h2 className="font-semibold">{r.user}</h2>
        <span className="text-lg font-semibold tabular-nums">{formatMoney(r.addedAmount)}</span>
      </div>
      <dl className="flex flex-col gap-1 text-sm">
        {lines.map(([label, value, warn]) => (
          <div key={label} className="flex justify-between gap-2">
            <dt className="text-muted-foreground">{label}</dt>
            <dd className={cn('tabular-nums', warn && 'text-destructive')}>{value}</dd>
          </div>
        ))}
      </dl>
    </Card>
  )
}
