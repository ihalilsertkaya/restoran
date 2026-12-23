import { ExternalLink, Search } from 'lucide-react'
import { useMemo, useState } from 'react'
import { useNavigate } from 'react-router'
import { ResponsiveDialog } from '@/components/ResponsiveDialog'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { Card } from '@/components/ui/card'
import { Input } from '@/components/ui/input'
import { Skeleton } from '@/components/ui/skeleton'
import { cn } from '@/lib/utils'
import { useOrder, useSales } from '../api/queries'
import type { OrderChannel, OrderStatus, PaymentMethod, SaleRow, SalesFilter } from '../api/types'
import { formatMoney, formatTime, METHOD_LABELS, toDateInput } from '../format'
import { ExcelLink } from '@/components/ExcelLink'
import { AuditHistory, CorrectionDialog, OrderActions, PaymentActions, type Correction } from './sales/SaleCorrections'

const CHANNEL_LABELS: Record<OrderChannel, string> = { DineIn: 'Masa', Takeaway: 'Paket', Trendyol: 'Trendyol' }

const STATUS: Record<OrderStatus, { label: string; variant: 'default' | 'secondary' | 'destructive' }> = {
  Open: { label: 'Açık', variant: 'secondary' },
  Paid: { label: 'Ödendi', variant: 'default' },
  Cancelled: { label: 'İptal', variant: 'destructive' },
}

type Period = 'today' | 'yesterday' | 'week' | 'month' | 'custom'

const PERIODS: { value: Period; label: string }[] = [
  { value: 'today', label: 'Bugün' },
  { value: 'yesterday', label: 'Dün' },
  { value: 'week', label: 'Bu hafta' },
  { value: 'month', label: 'Bu ay' },
  { value: 'custom', label: 'Tarih seç' },
]

/** Seçilen döneme göre [başlangıç, bitiş] (YYYY-MM-DD, yerel saat). Hafta pazartesi başlar. */
function periodRange(period: Exclude<Period, 'custom'>, now: Date): [string, string] {
  const today = new Date(now.getFullYear(), now.getMonth(), now.getDate())
  const day = (offset: number) => new Date(today.getFullYear(), today.getMonth(), today.getDate() + offset)
  switch (period) {
    case 'today':
      return [toDateInput(today), toDateInput(today)]
    case 'yesterday':
      return [toDateInput(day(-1)), toDateInput(day(-1))]
    case 'week':
      return [toDateInput(day(-((today.getDay() + 6) % 7))), toDateInput(today)]
    case 'month':
      return [toDateInput(new Date(today.getFullYear(), today.getMonth(), 1)), toDateInput(today)]
  }
}

function saleTitle(s: SaleRow) {
  if (s.channel === 'DineIn') return s.tableName ?? 'Masa'
  if (s.channel === 'Trendyol') return `Trendyol${s.externalNumber ? ` #${s.externalNumber}` : ''}`
  return 'Paket'
}

const formatDay = (iso: string) => new Date(iso).toLocaleDateString('tr-TR', { day: '2-digit', month: '2-digit' })

export default function SalesPage() {
  // Sayfa açıkken gün değişirse yenilemek yeterli; "bugün" sayfa açılışında sabitlenir.
  const [now] = useState(() => new Date())
  const [period, setPeriod] = useState<Period>('today')
  const [custom, setCustom] = useState<[string, string]>(() => periodRange('today', now))
  const [channel, setChannel] = useState<OrderChannel | ''>('')
  const [status, setStatus] = useState<OrderStatus | ''>('')
  const [method, setMethod] = useState<PaymentMethod | ''>('')
  const [search, setSearch] = useState('')
  const [selected, setSelected] = useState<number | null>(null)

  const [from, to] = period === 'custom' ? custom : periodRange(period, now)
  const filter: SalesFilter = {
    from,
    to,
    ...(channel && { channel }),
    ...(status && { status }),
    ...(method && { method }),
  }
  const sales = useSales(filter)
  const multiDay = from !== to

  const rows = useMemo(() => {
    const all = sales.data?.sales ?? []
    const q = search.trim().toLocaleLowerCase('tr')
    if (!q) return all
    return all.filter((s) =>
      [String(s.id), saleTitle(s), s.customerName, s.externalNumber, s.takenBy]
        .filter(Boolean)
        .some((v) => v!.toLocaleLowerCase('tr').includes(q)),
    )
  }, [sales.data, search])

  const summary = sales.data?.summary

  return (
    <div className="mx-auto flex max-w-5xl flex-col gap-4">
      <div className="flex items-center justify-between gap-2">
        <h1 className="text-xl font-semibold">Satışlar</h1>
        <ExcelLink from={from} to={to} />
      </div>

      <Card className="gap-3 p-4">
        <div className="flex flex-wrap gap-2">
          {PERIODS.map((p) => (
            <Button
              key={p.value}
              type="button"
              variant={period === p.value ? 'default' : 'outline'}
              className="h-10"
              onClick={() => {
                if (p.value === 'custom' && period !== 'custom') setCustom([from, to])
                setPeriod(p.value)
              }}
            >
              {p.label}
            </Button>
          ))}
        </div>
        {period === 'custom' && (
          <div className="flex flex-wrap items-center gap-2">
            <Input
              type="date"
              className="h-10 w-auto"
              value={custom[0]}
              max={custom[1]}
              onChange={(e) => e.target.value && setCustom([e.target.value, custom[1]])}
              aria-label="Başlangıç tarihi"
            />
            <span className="text-muted-foreground">–</span>
            <Input
              type="date"
              className="h-10 w-auto"
              value={custom[1]}
              min={custom[0]}
              max={toDateInput(now)}
              onChange={(e) => e.target.value && setCustom([custom[0], e.target.value])}
              aria-label="Bitiş tarihi"
            />
          </div>
        )}
        <div className="grid grid-cols-2 gap-2 sm:grid-cols-4">
          <Select label="Kanal" value={channel} onChange={(v) => setChannel(v as OrderChannel | '')} options={CHANNEL_LABELS} />
          <Select
            label="Durum"
            value={status}
            onChange={(v) => setStatus(v as OrderStatus | '')}
            options={{ Paid: 'Ödendi', Open: 'Açık', Cancelled: 'İptal' }}
          />
          <Select label="Ödeme" value={method} onChange={(v) => setMethod(v as PaymentMethod | '')} options={METHOD_LABELS} />
          <div className="relative col-span-2 sm:col-span-1">
            <Search className="pointer-events-none absolute top-1/2 left-3 size-4 -translate-y-1/2 text-muted-foreground" />
            <Input
              className="h-10 pl-9"
              placeholder="Ara: masa, no, müşteri"
              value={search}
              onChange={(e) => setSearch(e.target.value)}
              aria-label="Satışlarda ara"
            />
          </div>
        </div>
      </Card>

      {sales.isPending && <Skeleton className="h-64 rounded-xl" />}
      {sales.isError && <p className="text-destructive">Satışlar alınamadı: {sales.error.message}</p>}

      {summary && (
        <div className={cn('grid grid-cols-2 gap-3 md:grid-cols-4', sales.isFetching && 'opacity-60')}>
          <Stat label="Toplam satış" value={formatMoney(summary.total)} main />
          <Stat label="Ödenen adisyon" value={String(summary.paidCount)} />
          {(Object.keys(METHOD_LABELS) as PaymentMethod[])
            .filter((m) => summary.byMethod[m])
            .map((m) => (
              <Stat key={m} label={METHOD_LABELS[m]} value={formatMoney(summary.byMethod[m]!)} />
            ))}
          {summary.discountTotal > 0 && <Stat label="İndirim" value={formatMoney(summary.discountTotal)} />}
          {summary.openCount > 0 && <Stat label={`Açık adisyon (${summary.openCount})`} value={formatMoney(summary.openTotal)} />}
          {summary.cancelledCount > 0 && <Stat label="İptal edilen" value={String(summary.cancelledCount)} />}
        </div>
      )}

      {sales.data && (
        <Card className="gap-0 overflow-hidden p-0">
          {rows.length === 0 ? (
            <p className="p-6 text-center text-muted-foreground">Bu aralıkta satış yok.</p>
          ) : (
            <ul className="divide-y">
              {rows.map((s) => (
                <li key={s.id}>
                  <button
                    type="button"
                    className="flex w-full items-center gap-3 px-4 py-3 text-left hover:bg-muted/60 focus-visible:bg-muted focus-visible:outline-none"
                    onClick={() => setSelected(s.id)}
                  >
                    <div className="w-14 shrink-0 text-sm tabular-nums">
                      {multiDay && <div className="text-xs text-muted-foreground">{formatDay(s.closedAt ?? s.openedAt)}</div>}
                      {formatTime(s.closedAt ?? s.openedAt)}
                    </div>
                    <div className="min-w-0 flex-1">
                      <div className="flex flex-wrap items-center gap-x-2">
                        <span className="truncate font-medium">{saleTitle(s)}</span>
                        <span className="text-xs text-muted-foreground">#{s.id}</span>
                      </div>
                      <div className="truncate text-xs text-muted-foreground">
                        {[
                          CHANNEL_LABELS[s.channel],
                          `${s.itemCount} ürün`,
                          s.methods.map((m) => METHOD_LABELS[m]).join(' + '),
                          s.customerName,
                          s.takenBy,
                        ]
                          .filter(Boolean)
                          .join(' · ')}
                      </div>
                    </div>
                    <div className="flex shrink-0 flex-col items-end gap-1">
                      <span className={cn('font-semibold tabular-nums', s.status === 'Cancelled' && 'text-muted-foreground line-through')}>
                        {formatMoney(s.total)}
                      </span>
                      {s.status !== 'Paid' && <Badge variant={STATUS[s.status].variant}>{STATUS[s.status].label}</Badge>}
                    </div>
                  </button>
                </li>
              ))}
            </ul>
          )}
          {sales.data.truncated && (
            <p className="border-t p-3 text-center text-sm text-muted-foreground">
              İlk 1000 satış gösteriliyor. Daha kısa bir tarih aralığı seçin.
            </p>
          )}
        </Card>
      )}

      {selected !== null && <SaleDetail id={selected} onClose={() => setSelected(null)} />}
    </div>
  )
}

function Select({
  label,
  value,
  onChange,
  options,
}: {
  label: string
  value: string
  onChange: (value: string) => void
  options: Record<string, string>
}) {
  return (
    <select
      aria-label={label}
      className="h-10 rounded-md border border-input bg-transparent px-3 text-sm shadow-xs focus-visible:border-ring focus-visible:ring-[3px] focus-visible:ring-ring/50 focus-visible:outline-none dark:bg-input/30"
      value={value}
      onChange={(e) => onChange(e.target.value)}
    >
      <option value="">{label}: Tümü</option>
      {Object.entries(options).map(([key, text]) => (
        <option key={key} value={key}>
          {text}
        </option>
      ))}
    </select>
  )
}

function Stat({ label, value, main }: { label: string; value: string; main?: boolean }) {
  return (
    <Card className={cn('gap-1 p-4', main && 'border-primary/40 bg-primary/5')}>
      <span className="text-sm text-muted-foreground">{label}</span>
      <span className={cn('font-semibold tabular-nums', main ? 'text-2xl' : 'text-lg')}>{value}</span>
    </Card>
  )
}

/** Satışın salt-okunur detayı: ürünler, indirim, ödemeler. */
function SaleDetail({ id, onClose }: { id: number; onClose: () => void }) {
  const order = useOrder(id)
  const navigate = useNavigate()
  const [correction, setCorrection] = useState<Correction | null>(null)
  const o = order.data

  return (
    <ResponsiveDialog open onOpenChange={(open) => !open && onClose()} title={`Satış #${id}`}>
      {order.isPending && <Skeleton className="h-48 rounded-lg" />}
      {order.isError && <p className="text-destructive">Satış yüklenemedi: {order.error.message}</p>}
      {o && (
        <div className="flex flex-col gap-4 pb-2">
          <div className="flex flex-wrap items-center gap-2 text-sm">
            <Badge variant={STATUS[o.status].variant}>{STATUS[o.status].label}</Badge>
            <span>{o.channel === 'DineIn' ? (o.tableName ?? 'Masa') : CHANNEL_LABELS[o.channel]}</span>
            <span className="text-muted-foreground">
              {new Date(o.openedAt).toLocaleString('tr-TR', { dateStyle: 'short', timeStyle: 'short' })}
              {o.closedAt && ` → ${formatTime(o.closedAt)}`}
            </span>
          </div>
          {o.note && <p className="rounded-md bg-muted p-2 text-sm">Not: {o.note}</p>}

          <ul className="flex flex-col gap-1.5 text-sm">
            {o.items.map((i) => (
              <li key={i.id} className={cn('flex justify-between gap-3', i.isCancelled && 'text-muted-foreground line-through')}>
                <span className="min-w-0">
                  {i.quantity} × {i.productName}
                  {i.options && <span className="text-muted-foreground"> ({i.options})</span>}
                  {i.isComplimentary && <Badge variant="secondary" className="ml-1">İkram</Badge>}
                  {i.note && <span className="block text-xs text-muted-foreground">{i.note}</span>}
                </span>
                <span className="shrink-0 tabular-nums">{formatMoney(i.lineTotal)}</span>
              </li>
            ))}
          </ul>

          <div className="flex flex-col gap-1 border-t pt-3 text-sm">
            {o.discountAmount > 0 && (
              <Row label="Ara toplam" value={formatMoney(o.subtotal)} />
            )}
            {o.discountAmount > 0 && <Row label="İndirim" value={`− ${formatMoney(o.discountAmount)}`} />}
            {o.complimentaryAmount > 0 && <Row label="İkram (ücretsiz)" value={formatMoney(o.complimentaryAmount)} muted />}
            <Row label="Toplam" value={formatMoney(o.total)} strong />
          </div>

          <div className="flex flex-col gap-1 border-t pt-3 text-sm">
            <p className="font-medium">Ödemeler</p>
            {o.payments.length === 0 && <p className="text-muted-foreground">Ödeme yok.</p>}
            {o.payments.map((p) => (
              <div key={p.id} className="flex items-center gap-1">
                <div className="min-w-0 flex-1">
                  <Row
                    label={`${new Date(p.paidAt).toLocaleString('tr-TR', { dateStyle: 'short', timeStyle: 'short' })} · ${METHOD_LABELS[p.method]}${p.takenBy ? ` · ${p.takenBy}` : ''}`}
                    value={formatMoney(p.amount)}
                  />
                </div>
                <PaymentActions order={o} payment={p} onPick={setCorrection} />
              </div>
            ))}
            {o.status === 'Open' && o.remaining > 0 && <Row label="Kalan" value={formatMoney(o.remaining)} strong />}
          </div>

          {o.status === 'Open' && (
            <Button className="h-11" onClick={() => navigate(`/orders/${o.id}`)}>
              <ExternalLink /> Adisyonu aç
            </Button>
          )}
          <OrderActions order={o} onPick={setCorrection} />
          {o.channel === 'Trendyol' && o.status !== 'Cancelled' && (
            <p className="text-xs text-muted-foreground">Trendyol siparişlerinin iptali ve iadesi Trendyol üzerinden yapılır.</p>
          )}
          <AuditHistory orderId={o.id} />
          {correction && <CorrectionDialog order={o} correction={correction} onClose={() => setCorrection(null)} />}
        </div>
      )}
    </ResponsiveDialog>
  )
}

function Row({ label, value, strong, muted }: { label: string; value: string; strong?: boolean; muted?: boolean }) {
  return (
    <div className={cn('flex justify-between gap-3', strong && 'text-base font-semibold', muted && 'text-muted-foreground')}>
      <span className="min-w-0">{label}</span>
      <span className="shrink-0 tabular-nums">{value}</span>
    </div>
  )
}
