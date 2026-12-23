import { TrendingDown, TrendingUp } from 'lucide-react'
import { useState, type ReactNode } from 'react'
import { ExcelLink } from '@/components/ExcelLink'
import { Button } from '@/components/ui/button'
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/card'
import { Input } from '@/components/ui/input'
import { Skeleton } from '@/components/ui/skeleton'
import { cn } from '@/lib/utils'
import { usePeriodReport } from '../api/queries'
import type { OrderChannel, PeriodReport } from '../api/types'
import { formatMoney, toDateInput } from '../format'

type Period = 'week' | 'lastWeek' | 'month' | 'lastMonth' | 'year' | 'custom'

const PERIODS: { value: Period; label: string }[] = [
  { value: 'week', label: 'Bu hafta' },
  { value: 'lastWeek', label: 'Geçen hafta' },
  { value: 'month', label: 'Bu ay' },
  { value: 'lastMonth', label: 'Geçen ay' },
  { value: 'year', label: 'Bu yıl' },
  { value: 'custom', label: 'Tarih seç' },
]

const CHANNEL_LABELS: Record<OrderChannel, string> = { DineIn: 'Masa', Takeaway: 'Paket', Trendyol: 'Trendyol' }

const MONTHS = ['Ocak', 'Şubat', 'Mart', 'Nisan', 'Mayıs', 'Haziran', 'Temmuz', 'Ağustos', 'Eylül', 'Ekim', 'Kasım', 'Aralık']

/** Seçilen döneme göre [başlangıç, bitiş] (YYYY-MM-DD). Hafta pazartesi başlar; içinde bulunulan dönem bugünde biter. */
function periodRange(period: Exclude<Period, 'custom'>, now: Date): [string, string] {
  const y = now.getFullYear()
  const m = now.getMonth()
  const d = now.getDate()
  const monday = d - ((now.getDay() + 6) % 7)
  const date = (year: number, month: number, day: number) => toDateInput(new Date(year, month, day))
  switch (period) {
    case 'week':
      return [date(y, m, monday), date(y, m, d)]
    case 'lastWeek':
      return [date(y, m, monday - 7), date(y, m, monday - 1)]
    case 'month':
      return [date(y, m, 1), date(y, m, d)]
    case 'lastMonth':
      return [date(y, m - 1, 1), date(y, m, 0)]
    case 'year':
      return [date(y, 0, 1), date(y, m, d)]
  }
}

const formatDay = (iso: string, options: Intl.DateTimeFormatOptions) => new Date(`${iso}T12:00:00`).toLocaleDateString('tr-TR', options)

export default function PeriodReportPage() {
  const [now] = useState(() => new Date())
  const today = toDateInput(now)
  const [period, setPeriod] = useState<Period>('week')
  const [custom, setCustom] = useState<[string, string]>(() => periodRange('month', now))
  const [from, to] = period === 'custom' ? custom : periodRange(period, now)
  const report = usePeriodReport(from, to)
  const data = report.data

  return (
    <div className="mx-auto flex max-w-5xl flex-col gap-4">
      <div className="flex items-center justify-between gap-2">
        <h1 className="text-xl font-semibold">Raporlar</h1>
        <ExcelLink from={from} to={to} />
      </div>

      <Card>
        <CardContent className="flex flex-col gap-3">
          <div className="flex flex-wrap gap-2">
            {PERIODS.map((p) => (
              <Button key={p.value} variant={period === p.value ? 'default' : 'secondary'} className="h-10" onClick={() => setPeriod(p.value)}>
                {p.label}
              </Button>
            ))}
          </div>
          {period === 'custom' ? (
            <div className="flex flex-wrap items-center gap-2">
              <Input
                type="date"
                className="h-10 w-auto"
                aria-label="Başlangıç"
                value={custom[0]}
                max={today}
                onChange={(e) => e.target.value && setCustom([e.target.value, custom[1]])}
              />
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
              {custom[0] > custom[1] && <span className="text-sm text-destructive">Bitiş başlangıçtan önce olamaz</span>}
            </div>
          ) : (
            <p className="text-sm text-muted-foreground">
              {formatDay(from, { day: 'numeric', month: 'long', year: 'numeric' })} – {formatDay(to, { day: 'numeric', month: 'long', year: 'numeric' })}
            </p>
          )}
        </CardContent>
      </Card>

      {report.isPending && <Skeleton className="h-64 rounded-xl" />}
      {report.isError && <p className="text-destructive">Rapor alınamadı: {report.error.message}</p>}

      {data && (
        <div className={cn('flex flex-col gap-4', report.isPlaceholderData && 'opacity-60')}>
          <Summary report={data.report} previousTotal={data.previousTotal} previousFrom={data.previousFrom} previousTo={data.previousTo} />
          <TimeChart report={data.report} />
          <div className="grid gap-4 md:grid-cols-2">
            <ChannelCard report={data.report} />
            <HourCard report={data.report} />
          </div>
          <ProductsCard report={data.report} />
        </div>
      )}
    </div>
  )
}

function Summary({ report: r, previousTotal, previousFrom, previousTo }: { report: PeriodReport; previousTotal: number; previousFrom: string; previousTo: string }) {
  const dayCount = r.days.length
  const change = previousTotal > 0 ? ((r.total - previousTotal) / previousTotal) * 100 : null
  const previousLabel = `${formatDay(previousFrom, { day: 'numeric', month: 'short' })} – ${formatDay(previousTo, { day: 'numeric', month: 'short' })}`
  return (
    <div className="grid grid-cols-2 gap-3 md:grid-cols-4">
      <Stat label="Toplam ciro" value={formatMoney(r.total)} main>
        <span className="text-xs text-muted-foreground" title={`Önceki dönem: ${previousLabel}`}>
          {change === null ? (
            `Önceki dönem: ${formatMoney(previousTotal)}`
          ) : (
            <span className={cn('inline-flex items-center gap-1', change >= 0 ? 'text-emerald-700 dark:text-emerald-400' : 'text-destructive')}>
              {change >= 0 ? <TrendingUp className="size-3.5" /> : <TrendingDown className="size-3.5" />}
              %{Math.abs(change).toLocaleString('tr-TR', { maximumFractionDigits: 1 })} {change >= 0 ? 'artış' : 'düşüş'} (önceki: {formatMoney(previousTotal)})
            </span>
          )}
        </span>
      </Stat>
      <Stat label="Kapanan adisyon" value={String(r.paidOrderCount)} />
      <Stat label="Ortalama adisyon" value={r.paidOrderCount ? formatMoney(r.total / r.paidOrderCount) : '–'} />
      <Stat label="Günlük ortalama" value={formatMoney(r.total / dayCount)} />
      <Stat label="Nakit" value={formatMoney(r.cashTotal)} />
      <Stat label="Kredi kartı" value={formatMoney(r.cardTotal)} />
      <Stat label="IBAN" value={formatMoney(r.ibanTotal)} />
      <Stat label="Veresiye" value={formatMoney(r.debtTotal)} />
      {r.onlineTotal > 0 && <Stat label="Online (Trendyol)" value={formatMoney(r.onlineTotal)} />}
      <Stat label="İndirim" value={formatMoney(r.discountTotal)} />
      <Stat label="İkram" value={formatMoney(r.complimentaryTotal)} />
      <Stat label="İptal edilen sipariş" value={String(r.cancelledOrderCount)} />
      <Stat label="Veresiye tahsilatı" value={formatMoney(r.customerCollections)} />
      <Stat label="Tedarikçi ödemesi" value={formatMoney(r.supplierPayments)} />
      <Stat label="Giderler" value={formatMoney(r.expenseTotal)} />
      <Stat label="Mal alımı (tedarikçi)" value={formatMoney(r.supplierPurchases)} />
      <Stat label="Net kâr (ciro − gider − mal alımı)" value={formatMoney(r.netProfit)} main />
    </div>
  )
}

function Stat({ label, value, main, children }: { label: string; value: string; main?: boolean; children?: ReactNode }) {
  return (
    <div className={cn('flex flex-col gap-1 rounded-xl border bg-card p-3', main && 'col-span-2 border-primary/30 bg-primary/5 md:col-span-2')}>
      <span className="text-sm text-muted-foreground">{label}</span>
      <span className={cn('font-semibold tabular-nums', main ? 'text-2xl' : 'text-lg')}>{value}</span>
      {children}
    </div>
  )
}

type Bar = { key: string; label: string; title: string; total: number; orderCount: number }

/** 62 günden uzun dönemler aylara toplanır, yoksa çubuklar okunmaz. */
function toBars(r: PeriodReport): Bar[] {
  if (r.days.length <= 62) {
    return r.days.map((d) => ({
      key: d.date,
      label: r.days.length <= 7 ? formatDay(d.date, { weekday: 'short' }) : formatDay(d.date, { day: 'numeric' }),
      title: formatDay(d.date, { weekday: 'long', day: 'numeric', month: 'long' }),
      total: d.total,
      orderCount: d.orderCount,
    }))
  }
  const months = new Map<string, Bar>()
  for (const d of r.days) {
    const key = d.date.slice(0, 7)
    const month = Number(d.date.slice(5, 7)) - 1
    const bar = months.get(key) ?? { key, label: MONTHS[month].slice(0, 3), title: `${MONTHS[month]} ${d.date.slice(0, 4)}`, total: 0, orderCount: 0 }
    bar.total += d.total
    bar.orderCount += d.orderCount
    months.set(key, bar)
  }
  return [...months.values()]
}

function TimeChart({ report }: { report: PeriodReport }) {
  const bars = toBars(report)
  const max = Math.max(...bars.map((b) => b.total), 0)
  const [selected, setSelected] = useState<string | null>(null)
  const active = bars.find((b) => b.key === selected)
  const monthly = report.days.length > 62

  if (bars.length <= 1) return null
  return (
    <Card>
      <CardHeader>
        <CardTitle>{monthly ? 'Aylık ciro' : 'Günlük ciro'}</CardTitle>
      </CardHeader>
      <CardContent className="flex flex-col gap-2">
        <p className="h-5 text-sm text-muted-foreground">
          {active ? (
            <>
              <span className="font-medium text-foreground">{active.title}</span>: {formatMoney(active.total)} · {active.orderCount} adisyon
            </>
          ) : (
            'Ayrıntı için bir çubuğa dokunun'
          )}
        </p>
        <div className="overflow-x-auto">
          <div className="flex h-44 items-end gap-1" style={{ minWidth: bars.length * 18 }}>
            {bars.map((b) => (
              <button
                key={b.key}
                type="button"
                title={`${b.title}: ${formatMoney(b.total)}`}
                aria-label={`${b.title}: ${formatMoney(b.total)}`}
                className="group flex h-full min-w-0 flex-1 flex-col items-center justify-end gap-1"
                onClick={() => setSelected(selected === b.key ? null : b.key)}
              >
                <span
                  className={cn(
                    'w-full max-w-10 rounded-t bg-primary/70 transition-colors group-hover:bg-primary',
                    selected === b.key && 'bg-primary',
                    b.total === 0 && 'bg-muted',
                  )}
                  style={{ height: `${max > 0 ? Math.max((b.total / max) * 100, b.total > 0 ? 2 : 1) : 1}%` }}
                />
                <span className="truncate text-[11px] text-muted-foreground">{b.label}</span>
              </button>
            ))}
          </div>
        </div>
      </CardContent>
    </Card>
  )
}

function ShareRow({ label, detail, value, share }: { label: string; detail: string; value: string; share: number }) {
  return (
    <div className="flex flex-col gap-1">
      <div className="flex items-baseline justify-between gap-2 text-sm">
        <span>
          {label} <span className="text-muted-foreground">· {detail}</span>
        </span>
        <span className="font-medium tabular-nums">{value}</span>
      </div>
      <div className="h-2 overflow-hidden rounded-full bg-muted">
        <div className="h-full rounded-full bg-primary/70" style={{ width: `${Math.min(share * 100, 100)}%` }} />
      </div>
    </div>
  )
}

function ChannelCard({ report }: { report: PeriodReport }) {
  return (
    <Card>
      <CardHeader>
        <CardTitle>Kanallar</CardTitle>
      </CardHeader>
      <CardContent className="flex flex-col gap-3">
        {report.byChannel.length === 0 && <p className="text-sm text-muted-foreground">Bu dönemde satış yok.</p>}
        {report.byChannel.map((c) => (
          <ShareRow
            key={c.channel}
            label={CHANNEL_LABELS[c.channel]}
            detail={`${c.orderCount} adisyon`}
            value={formatMoney(c.total)}
            share={report.total > 0 ? c.total / report.total : 0}
          />
        ))}
      </CardContent>
    </Card>
  )
}

function HourCard({ report }: { report: PeriodReport }) {
  const hours = report.byHour.filter((h) => h.total !== 0 || h.orderCount > 0)
  const max = Math.max(...hours.map((h) => h.total), 0)
  return (
    <Card>
      <CardHeader>
        <CardTitle>Saatlere göre</CardTitle>
      </CardHeader>
      <CardContent className="flex flex-col gap-3">
        {hours.length === 0 && <p className="text-sm text-muted-foreground">Bu dönemde satış yok.</p>}
        {hours.map((h) => (
          <ShareRow
            key={h.hour}
            label={`${String(h.hour).padStart(2, '0')}:00–${String(h.hour + 1).padStart(2, '0')}:00`}
            detail={`${h.orderCount} adisyon`}
            value={formatMoney(h.total)}
            share={max > 0 ? h.total / max : 0}
          />
        ))}
      </CardContent>
    </Card>
  )
}

function ProductsCard({ report }: { report: PeriodReport }) {
  return (
    <Card>
      <CardHeader>
        <CardTitle>En çok satan ürünler</CardTitle>
      </CardHeader>
      <CardContent>
        {report.topProducts.length === 0 ? (
          <p className="text-sm text-muted-foreground">Bu dönemde satılan ürün yok.</p>
        ) : (
          <table className="w-full text-sm">
            <thead className="text-left text-muted-foreground">
              <tr>
                <th className="w-8 pb-2 font-normal">#</th>
                <th className="pb-2 font-normal">Ürün</th>
                <th className="pb-2 text-right font-normal">Adet</th>
                <th className="pb-2 text-right font-normal">Tutar</th>
              </tr>
            </thead>
            <tbody>
              {report.topProducts.map((p, i) => (
                <tr key={p.productName} className="border-t">
                  <td className="py-2 text-muted-foreground">{i + 1}</td>
                  <td className="py-2">{p.productName}</td>
                  <td className="py-2 text-right tabular-nums">{p.quantity}</td>
                  <td className="py-2 text-right tabular-nums">{formatMoney(p.total)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        )}
      </CardContent>
    </Card>
  )
}
