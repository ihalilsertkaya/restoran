import { ChevronDown, Search } from 'lucide-react'
import { useMemo, useState } from 'react'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { Card, CardContent } from '@/components/ui/card'
import { Input } from '@/components/ui/input'
import { Skeleton } from '@/components/ui/skeleton'
import { cn } from '@/lib/utils'
import { useTrendyolHistory } from '../../api/queries'
import type { TrendyolOrder } from '../../api/types'
import { formatMoney, toDateInput } from '../../format'

type Period = 'today' | 'yesterday' | 'week' | 'month' | 'custom'
type StatusFilter = 'all' | 'delivered' | 'cancelled' | 'active'

const PERIODS: { value: Period; label: string }[] = [
  { value: 'today', label: 'Bugün' },
  { value: 'yesterday', label: 'Dün' },
  { value: 'week', label: 'Bu hafta' },
  { value: 'month', label: 'Bu ay' },
  { value: 'custom', label: 'Tarih seç' },
]

const STATUS_FILTERS: { value: StatusFilter; label: string }[] = [
  { value: 'all', label: 'Tümü' },
  { value: 'delivered', label: 'Teslim edilen' },
  { value: 'cancelled', label: 'İptal / red' },
  { value: 'active', label: 'Devam eden' },
]

const STATUS_LABEL: Record<string, string> = {
  Created: 'Yeni',
  Picking: 'Hazırlanıyor',
  Invoiced: 'Hazır',
  Shipped: 'Yolda',
  Delivered: 'Teslim edildi',
  Cancelled: 'İptal',
  UnSupplied: 'Reddedildi',
}

const isCancelled = (o: TrendyolOrder) => o.status === 'Cancelled' || o.status === 'UnSupplied'

function periodRange(period: Exclude<Period, 'custom'>, now: Date): [string, string] {
  const y = now.getFullYear()
  const m = now.getMonth()
  const d = now.getDate()
  const date = (day: number, month = m) => toDateInput(new Date(y, month, day))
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

function matches(o: TrendyolOrder, status: StatusFilter, query: string) {
  if (status === 'delivered' && o.status !== 'Delivered') return false
  if (status === 'cancelled' && !isCancelled(o)) return false
  if (status === 'active' && (o.status === 'Delivered' || isCancelled(o))) return false
  if (!query) return true
  const q = query.toLocaleLowerCase('tr')
  return [o.customerName, o.orderNumber, o.orderCode, o.packageId, o.phone, o.address, ...o.items.map((i) => i.name)]
    .filter(Boolean)
    .some((v) => v!.toLocaleLowerCase('tr').includes(q))
}

/** Trendyol'dan gelmiş geçmiş siparişler: tarih aralığı, durum ve arama ile. */
export default function TrendyolHistory() {
  const [now] = useState(() => new Date())
  const today = toDateInput(now)
  const [period, setPeriod] = useState<Period>('today')
  const [custom, setCustom] = useState<[string, string]>(() => periodRange('week', now))
  const [status, setStatus] = useState<StatusFilter>('all')
  const [query, setQuery] = useState('')
  const [from, to] = period === 'custom' ? custom : periodRange(period, now)
  const history = useTrendyolHistory(from, to)

  const all = history.data?.orders
  const rows = useMemo(() => (all ?? []).filter((o) => matches(o, status, query.trim())), [all, status, query])
  const delivered = (all ?? []).filter((o) => !isCancelled(o))
  const cancelledCount = (all ?? []).length - delivered.length

  return (
    <div className="flex flex-col gap-4">
      <Card>
        <CardContent className="flex flex-col gap-3">
          <div className="flex flex-wrap gap-2">
            {PERIODS.map((p) => (
              <Button key={p.value} variant={period === p.value ? 'default' : 'secondary'} className="h-10" onClick={() => setPeriod(p.value)}>
                {p.label}
              </Button>
            ))}
          </div>
          {period === 'custom' && (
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
            </div>
          )}
          <div className="flex flex-col gap-2 sm:flex-row">
            <div className="flex flex-wrap gap-1 rounded-lg bg-muted p-1">
              {STATUS_FILTERS.map((s) => (
                <button
                  key={s.value}
                  type="button"
                  className={cn(
                    'h-8 rounded-md px-3 text-sm text-muted-foreground',
                    status === s.value && 'bg-background font-medium text-foreground shadow-sm',
                  )}
                  onClick={() => setStatus(s.value)}
                >
                  {s.label}
                </button>
              ))}
            </div>
            <div className="relative flex-1">
              <Search className="pointer-events-none absolute top-1/2 left-3 size-4 -translate-y-1/2 text-muted-foreground" />
              <Input
                className="h-10 pl-9"
                placeholder="Ara: müşteri, sipariş no, ürün"
                aria-label="Trendyol siparişlerinde ara"
                value={query}
                onChange={(e) => setQuery(e.target.value)}
              />
            </div>
          </div>
        </CardContent>
      </Card>

      {history.isPending && <Skeleton className="h-48 rounded-xl" />}
      {history.isError && <p className="text-destructive">Siparişler alınamadı: {history.error.message}</p>}

      {all && (
        <div className={cn('flex flex-col gap-4', history.isPlaceholderData && 'opacity-60')}>
          <div className="grid grid-cols-3 gap-3">
            <Stat label="Sipariş" value={String(delivered.length)} />
            <Stat label="Tutar" value={formatMoney(delivered.reduce((sum, o) => sum + o.total, 0))} />
            <Stat label="İptal / red" value={String(cancelledCount)} />
          </div>
          {history.data?.truncated && <p className="text-sm text-muted-foreground">Çok fazla sipariş var; en yeni 1000 tanesi gösteriliyor.</p>}
          {rows.length === 0 ? (
            <p className="rounded-xl border border-dashed p-8 text-center text-muted-foreground">Bu aralıkta sipariş yok.</p>
          ) : (
            <Card className="gap-0 divide-y overflow-hidden py-0">
              {rows.map((o) => (
                <HistoryRow key={o.orderId} order={o} showDate={from !== to} />
              ))}
            </Card>
          )}
        </div>
      )}
    </div>
  )
}

function Stat({ label, value }: { label: string; value: string }) {
  return (
    <div className="flex flex-col gap-1 rounded-xl border bg-card p-3">
      <span className="text-sm text-muted-foreground">{label}</span>
      <span className="text-lg font-semibold tabular-nums">{value}</span>
    </div>
  )
}

function HistoryRow({ order: o, showDate }: { order: TrendyolOrder; showDate: boolean }) {
  const [open, setOpen] = useState(false)
  const received = new Date(o.receivedAt)
  const cancelled = isCancelled(o)
  return (
    <div>
      <button type="button" className="flex w-full items-center gap-3 p-3 text-left hover:bg-muted/50" onClick={() => setOpen(!open)} aria-expanded={open}>
        <span className="w-14 shrink-0 text-sm text-muted-foreground tabular-nums">
          {showDate && <span className="block text-xs">{received.toLocaleDateString('tr-TR', { day: '2-digit', month: '2-digit' })}</span>}
          {received.toLocaleTimeString('tr-TR', { hour: '2-digit', minute: '2-digit' })}
        </span>
        <span className="min-w-0 flex-1">
          <span className="block truncate font-medium">
            {o.customerName ?? 'Müşteri'} <span className="text-xs font-normal text-muted-foreground">#{o.orderNumber ?? o.packageId}</span>
          </span>
          <span className="block truncate text-sm text-muted-foreground">
            {o.items.map((i) => `${i.quantity}× ${i.name}`).join(', ')}
          </span>
        </span>
        <span className="flex shrink-0 flex-col items-end gap-1">
          <span className={cn('font-medium tabular-nums', cancelled && 'text-muted-foreground line-through')}>{formatMoney(o.total)}</span>
          <Badge variant={cancelled ? 'destructive' : o.status === 'Delivered' ? 'secondary' : 'default'}>{STATUS_LABEL[o.status] ?? o.status}</Badge>
        </span>
        <ChevronDown className={cn('size-4 shrink-0 text-muted-foreground transition-transform', open && 'rotate-180')} />
      </button>
      {open && (
        <div className="flex flex-col gap-2 bg-muted/30 px-3 pt-1 pb-3 text-sm">
          <ul className="flex flex-col gap-1">
            {o.items.map((i, index) => (
              <li key={index} className="flex justify-between gap-2">
                <span>
                  {i.quantity} × {i.name}
                  {i.options && <span className="block text-xs text-muted-foreground">{i.options}</span>}
                </span>
                <span className="tabular-nums">{formatMoney(i.unitPrice * i.quantity)}</span>
              </li>
            ))}
          </ul>
          <dl className="grid grid-cols-[auto_1fr] gap-x-3 gap-y-1 border-t pt-2 text-muted-foreground">
            <dt>Ödeme</dt>
            <dd className="text-foreground">{o.isPrepaid ? 'Online (önceden ödenmiş)' : (o.paymentDetail ?? o.paymentType ?? 'Kapıda')}</dd>
            {o.isStorePickup ? (
              <>
                <dt>Teslimat</dt>
                <dd className="text-foreground">Gel al</dd>
              </>
            ) : (
              o.address && (
                <>
                  <dt>Adres</dt>
                  <dd className="text-foreground">{o.address}</dd>
                </>
              )
            )}
            {o.phone && (
              <>
                <dt>Telefon</dt>
                <dd className="text-foreground">{o.phone}</dd>
              </>
            )}
            {o.note && (
              <>
                <dt>Not</dt>
                <dd className="text-foreground">{o.note}</dd>
              </>
            )}
            {o.acceptedAt && (
              <>
                <dt>Kabul</dt>
                <dd className="text-foreground">{new Date(o.acceptedAt).toLocaleTimeString('tr-TR', { hour: '2-digit', minute: '2-digit' })}</dd>
              </>
            )}
          </dl>
        </div>
      )}
    </div>
  )
}
