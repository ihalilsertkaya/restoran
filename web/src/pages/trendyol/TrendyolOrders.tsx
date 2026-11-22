import { useMutation, useQueryClient } from '@tanstack/react-query'
import { ChefHat, Clock, MapPin, Phone, RefreshCw, Truck } from 'lucide-react'
import { useState } from 'react'
import { Link } from 'react-router'
import { toast } from 'sonner'
import { ResponsiveDialog, DialogActions } from '@/components/ResponsiveDialog'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { Card } from '@/components/ui/card'
import { cn } from '@/lib/utils'
import { api } from '../../api/client'
import { keys, useReasons, useTrendyolOrders, useTrendyolStatus } from '../../api/queries'
import type { TrendyolOrder } from '../../api/types'
import { formatMoney, formatTime, useNow } from '../../format'

const PREP_CHOICES = [15, 20, 25, 30, 40, 50, 60]

const STATUS_LABEL: Record<string, string> = {
  Created: 'Yeni',
  Picking: 'Hazırlanıyor',
  Invoiced: 'Hazır',
  Shipped: 'Yolda',
  Delivered: 'Teslim edildi',
  Cancelled: 'İptal (müşteri/platform)',
  UnSupplied: 'Reddedildi',
}

const PAYMENT_LABEL: Record<string, string> = {
  CASH: 'nakit',
  CARD: 'kredi kartı',
  SODEXO_CARD: 'Pluxee kart',
  MULTINET_CARD: 'Multinet kart',
  EDENRED_CARD: 'Edenred kart',
  SETCARD_CARD: 'Setcard kart',
}

/** Sipariş akışı: yeni siparişler (kabul/reddet) → hazırlanıyor → hazır → yolda → teslim. */
export default function TrendyolOrders() {
  const orders = useTrendyolOrders()
  const status = useTrendyolStatus()
  const queryClient = useQueryClient()
  const now = useNow()

  const sync = useMutation({
    mutationFn: () => api.post('/trendyol/sync'),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: keys.trendyol })
      toast.success('Trendyol kontrol edildi')
    },
  })

  const all = orders.data ?? []
  const fresh = all.filter((o) => o.status === 'Created' && o.localStatus === 'Open')
  const active = all.filter((o) => ['Picking', 'Invoiced', 'Shipped'].includes(o.status) && o.localStatus === 'Open')
  const done = all.filter((o) => !fresh.includes(o) && !active.includes(o))

  return (
    <div className="flex flex-col gap-4">
      <div className="flex flex-wrap items-center justify-between gap-2 rounded-xl border bg-card px-4 py-3">
        <p className={cn('text-sm', status.data?.lastError ? 'font-medium text-destructive' : 'text-muted-foreground')}>
          {status.data?.lastError
            ? `Siparişler çekilemiyor: ${status.data.lastError}`
            : status.data?.lastOkAt
              ? `Bağlı · son kontrol ${formatTime(status.data.lastOkAt)}${status.data.useStage ? ' · TEST ortamı' : ''}`
              : 'Bağlanıyor…'}
        </p>
        <Button variant="outline" className="h-10 px-3" onClick={() => sync.mutate()} disabled={sync.isPending}>
          <RefreshCw className={sync.isPending ? 'animate-spin' : ''} /> Şimdi kontrol et
        </Button>
      </div>

      <Section title="Yeni siparişler" count={fresh.length} empty="Bekleyen yeni sipariş yok.">
        {fresh.map((o) => (
          <OrderCard key={o.orderId} order={o} now={now} defaultPrep={status.data?.defaultPrepMinutes ?? 25} />
        ))}
      </Section>
      <Section title="Hazırlanıyor / yolda" count={active.length} empty="Hazırlanan sipariş yok.">
        {active.map((o) => (
          <OrderCard key={o.orderId} order={o} now={now} defaultPrep={25} />
        ))}
      </Section>
      {done.length > 0 && (
        <Section title="Son 24 saatte tamamlananlar" count={done.length} empty="">
          {done.map((o) => (
            <OrderCard key={o.orderId} order={o} now={now} defaultPrep={25} />
          ))}
        </Section>
      )}
    </div>
  )
}

function Section({ title, count, empty, children }: { title: string; count: number; empty: string; children: React.ReactNode }) {
  return (
    <section className="flex flex-col gap-3">
      <h2 className="flex items-center gap-2 text-sm font-semibold tracking-wide text-muted-foreground uppercase">
        {title} <Badge variant="secondary">{count}</Badge>
      </h2>
      {count === 0 ? empty && <p className="rounded-xl border border-dashed p-6 text-center text-muted-foreground">{empty}</p> : <div className="grid gap-3 lg:grid-cols-2">{children}</div>}
    </section>
  )
}

function OrderCard({ order, now, defaultPrep }: { order: TrendyolOrder; now: number; defaultPrep: number }) {
  const queryClient = useQueryClient()
  const [prep, setPrep] = useState(defaultPrep)
  const [rejecting, setRejecting] = useState(false)
  const refresh = () => queryClient.invalidateQueries({ queryKey: keys.trendyol })

  const act = useMutation({
    mutationFn: async (action: 'accept' | 'ready' | 'ship' | 'deliver') => {
      const body = action === 'accept' ? { preparationMinutes: prep } : undefined
      return api.post<{ kitchenWarning?: string | null } | void>(`/trendyol/orders/${order.orderId}/${action}`, body)
    },
    onSuccess: (result, action) => {
      refresh()
      const warning = result && 'kitchenWarning' in result ? result.kitchenWarning : null
      if (warning) toast.warning(`Sipariş kabul edildi ama mutfak fişi basılamadı: ${warning}`)
      else toast.success({ accept: 'Sipariş kabul edildi, mutfağa gönderildi', ready: 'Hazır olarak bildirildi', ship: 'Yola çıktı bildirildi', deliver: 'Teslim edildi' }[action])
    },
  })

  const waiting = Math.max(0, Math.floor((now - new Date(order.receivedAt).getTime()) / 60_000))
  const due = order.dueAt ? Math.ceil((new Date(order.dueAt).getTime() - now) / 60_000) : null
  const closed = order.localStatus !== 'Open'
  const paymentText = order.isPrepaid
    ? 'Online ödendi'
    : `Kapıda ${PAYMENT_LABEL[order.paymentDetail ?? ''] ?? order.paymentDetail?.toLocaleLowerCase('tr') ?? 'ödeme'}`

  return (
    <Card className={cn('gap-3 p-4', order.status === 'Created' && 'border-primary ring-1 ring-primary', closed && 'opacity-70')}>
      <div className="flex items-start justify-between gap-2">
        <div>
          <p className="text-lg font-bold">
            #{order.orderCode ?? order.orderNumber}
            <span className="ml-2 text-sm font-normal text-muted-foreground">{order.orderNumber}</span>
          </p>
          <p className="flex items-center gap-1.5 text-sm text-muted-foreground">
            <Clock className="size-3.5" /> {formatTime(order.receivedAt)} · {waiting} dk önce
            {due !== null && order.status === 'Picking' && (
              <span className={cn('font-medium', due < 0 ? 'text-destructive' : 'text-foreground')}>· hazır olmalı: {due < 0 ? `${-due} dk geçti` : `${due} dk`}</span>
            )}
          </p>
        </div>
        <div className="flex flex-col items-end gap-1">
          <Badge variant={order.status === 'Created' ? 'default' : 'secondary'}>{STATUS_LABEL[order.status] ?? order.status}</Badge>
          <Badge variant="outline" className={cn(order.isPrepaid ? 'border-success text-success' : 'border-occupied-foreground text-occupied-foreground')}>
            {paymentText}
          </Badge>
        </div>
      </div>

      <ul className="flex flex-col divide-y rounded-lg border">
        {order.items.map((item, i) => (
          <li key={i} className="px-3 py-2">
            <p className="flex justify-between gap-2 font-medium">
              <span>
                {item.quantity} × {item.name}
              </span>
              <span className="tabular-nums">{formatMoney(item.unitPrice * item.quantity)}</span>
            </p>
            {item.options && <p className="text-sm text-muted-foreground">+ {item.options}</p>}
          </li>
        ))}
      </ul>

      {order.note && <p className="rounded-lg bg-occupied px-3 py-2 text-sm font-medium text-occupied-foreground">Müşteri notu: {order.note}</p>}
      {(order.customerName || order.phone || order.address) && order.isOwnCourier && !order.isStorePickup && (
        <div className="flex flex-col gap-1 text-sm">
          {order.customerName && <p className="font-medium">{order.customerName}</p>}
          {order.phone && (
            <a href={`tel:${order.phone}`} className="flex items-center gap-1.5 text-primary">
              <Phone className="size-3.5" /> {order.phone}
            </a>
          )}
          {order.address && (
            <p className="flex items-start gap-1.5 text-muted-foreground">
              <MapPin className="mt-0.5 size-3.5 shrink-0" /> {order.address}
            </p>
          )}
        </div>
      )}
      {order.isStorePickup && <Badge className="self-start bg-gift text-white">Gel-al sipariş</Badge>}
      {order.partialCancel && <p className="text-sm font-medium text-destructive">Trendyol'da bazı ürünler iptal edilmiş; kalemleri Trendyol panelinden kontrol edin.</p>}
      {order.totalMismatch && (
        <p className="text-xs text-muted-foreground">
          Trendyol toplamı {formatMoney(order.externalTotal)}, adisyon toplamı {formatMoney(order.total)} (teslimat ücreti, kupon veya komisyon farkı olabilir).
        </p>
      )}

      <div className="flex items-center justify-between border-t pt-3">
        <span className="text-xl font-bold tabular-nums">{formatMoney(order.total)}</span>
        <Link to={`/orders/${order.orderId}`} className="text-sm text-primary underline-offset-4 hover:underline">
          Adisyonu aç
        </Link>
      </div>

      {!closed && order.status === 'Created' && (
        <>
          <div className="flex flex-wrap items-center gap-2">
            <span className="text-sm text-muted-foreground">Hazırlık süresi:</span>
            {PREP_CHOICES.map((m) => (
              <Button key={m} variant={m === prep ? 'default' : 'outline'} className="h-10 px-3" onClick={() => setPrep(m)}>
                {m} dk
              </Button>
            ))}
          </div>
          <div className="grid grid-cols-[1fr_auto] gap-2">
            <Button className="h-12 text-base" onClick={() => act.mutate('accept')} disabled={act.isPending}>
              <ChefHat /> Kabul et ({prep} dk)
            </Button>
            <Button variant="outline" className="h-12 text-destructive" onClick={() => setRejecting(true)}>
              Reddet
            </Button>
          </div>
        </>
      )}
      {!closed && order.status === 'Picking' && (
        <div className="grid grid-cols-[1fr_auto] gap-2">
          <Button className="h-12 text-base" onClick={() => act.mutate('ready')} disabled={act.isPending}>
            Hazır
          </Button>
          <Button variant="outline" className="h-12 text-destructive" onClick={() => setRejecting(true)}>
            İptal
          </Button>
        </div>
      )}
      {!closed && order.status === 'Invoiced' && (
        <div className="grid grid-cols-[1fr_auto] gap-2">
          {order.isOwnCourier ? (
            <Button className="h-12 text-base" onClick={() => act.mutate('ship')} disabled={act.isPending}>
              <Truck /> Yola çıktı
            </Button>
          ) : (
            <p className="flex items-center text-sm text-muted-foreground">Kurye Trendyol tarafından atanacak.</p>
          )}
          <Button variant="outline" className="h-12 text-destructive" onClick={() => setRejecting(true)}>
            İptal
          </Button>
        </div>
      )}
      {!closed && order.status === 'Shipped' && order.isOwnCourier && (
        <Button className="h-12 text-base" onClick={() => act.mutate('deliver')} disabled={act.isPending}>
          Teslim edildi
        </Button>
      )}
      {!closed && order.status === 'Picking' && order.isStorePickup && (
        <Button variant="outline" className="h-11" onClick={() => act.mutate('deliver')} disabled={act.isPending}>
          Müşteri teslim aldı
        </Button>
      )}

      <RejectDialog order={order} open={rejecting} onClose={() => setRejecting(false)} onDone={refresh} />
    </Card>
  )
}

function RejectDialog({ order, open, onClose, onDone }: { order: TrendyolOrder; open: boolean; onClose: () => void; onDone: () => void }) {
  const reasons = useReasons('reject-reasons')
  const [reasonId, setReasonId] = useState<number | null>(null)
  const reject = useMutation({
    mutationFn: () => api.post(`/trendyol/orders/${order.orderId}/reject`, { reasonId }),
    onSuccess: () => {
      toast.success('Sipariş iptal edildi, Trendyol\'a bildirildi')
      onDone()
      onClose()
    },
  })

  return (
    <ResponsiveDialog open={open} onOpenChange={(o) => !o && onClose()} title="Siparişi iptal et" description={`#${order.orderCode ?? order.orderNumber} · müşteriye iptal nedeni gösterilir`}>
      <div className="flex flex-col gap-2">
        {(reasons.data ?? []).map((r) => (
          <Button key={r.id} variant={r.id === reasonId ? 'default' : 'outline'} className="h-12 justify-start text-base" onClick={() => setReasonId(r.id)}>
            {r.name}
          </Button>
        ))}
      </div>
      <DialogActions>
        <Button variant="outline" className="h-12 text-base" onClick={onClose}>
          Vazgeç
        </Button>
        <Button variant="destructive" className="h-12 text-base" disabled={reasonId === null || reject.isPending} onClick={() => reject.mutate()}>
          İptal et
        </Button>
      </DialogActions>
    </ResponsiveDialog>
  )
}
