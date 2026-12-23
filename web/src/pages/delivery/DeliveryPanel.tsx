import { Bike, MapPin, Phone, UserPlus } from 'lucide-react'
import { useState } from 'react'
import { Button } from '@/components/ui/button'
import { api } from '../../api/client'
import { useCouriers, useOrderMutation } from '../../api/queries'
import type { Order } from '../../api/types'
import { formatTime } from '../../format'
import { PackageOrderDialog } from './PackageOrderDialog'

/** Paket siparişin müşteri ve kurye bilgisi (adisyonun üstünde). */
export function DeliveryPanel({ order }: { order: Order }) {
  const [adding, setAdding] = useState(false)
  const couriers = useCouriers()
  const mutation = useOrderMutation()
  const isOpen = order.status === 'Open'
  const active = (couriers.data ?? []).filter((c) => c.isActive || c.id === order.courierId)

  function assign(courierId: number | null) {
    mutation.mutate(() => api.post<Order>(`/orders/${order.id}/courier`, { courierId }))
  }

  return (
    <div className="mt-3 flex flex-col gap-2 rounded-xl border bg-muted/30 p-3 text-sm">
      {order.customerName ? (
        <>
          <div className="flex items-center justify-between gap-2">
            <span className="font-semibold">{order.customerName}</span>
            <a href={`tel:${order.customerPhone}`} className="flex items-center gap-1 text-muted-foreground tabular-nums">
              <Phone className="size-3.5" /> {order.customerPhone}
            </a>
          </div>
          {order.deliveryAddress && (
            <p className="flex gap-1.5 text-muted-foreground">
              <MapPin className="mt-0.5 size-3.5 shrink-0" /> {order.deliveryAddress}
            </p>
          )}
        </>
      ) : (
        isOpen && (
          <Button variant="outline" size="sm" className="h-9 self-start" onClick={() => setAdding(true)}>
            <UserPlus /> Müşteri ekle
          </Button>
        )
      )}

      {(order.customerName || order.courierId) && (
        <div className="flex flex-wrap items-center gap-2">
          <Bike className="size-4 text-muted-foreground" />
          {active.length === 0 ? (
            <span className="text-muted-foreground">Kurye tanımlı değil (Ayarlar → Kuryeler)</span>
          ) : (
            <select
              aria-label="Kurye"
              className="h-9 min-w-0 flex-1 rounded-md border bg-background px-2"
              value={order.courierId ?? ''}
              disabled={order.status === 'Cancelled' || mutation.isPending}
              onChange={(e) => assign(e.target.value ? Number(e.target.value) : null)}
            >
              <option value="">Kurye seçilmedi</option>
              {active.map((c) => (
                <option key={c.id} value={c.id}>
                  {c.name}
                </option>
              ))}
            </select>
          )}
          {order.dispatchedAt && <span className="text-xs text-muted-foreground">Yola çıktı {formatTime(order.dispatchedAt)}</span>}
        </div>
      )}
      <PackageOrderDialog open={adding} onClose={() => setAdding(false)} attachTo={order} />
    </div>
  )
}
