import { CalendarClock, Clock, ShoppingBag } from 'lucide-react'
import { useState, type ReactNode } from 'react'
import { PackageOrderDialog } from './delivery/PackageOrderDialog'
import { useNavigate } from 'react-router'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { Skeleton } from '@/components/ui/skeleton'
import { ToggleGroup, ToggleGroupItem } from '@/components/ui/toggle-group'
import { cn } from '@/lib/utils'
import { orderApi, useOpenOrders, useOrderMutation, useReservations, useTables } from '../api/queries'
import type { Table } from '../api/types'
import { formatElapsed, formatMoney, formatTime, minutesSince, toDateInput, useNow } from '../format'

/** Bu süreyi geçen masalar kırmızıyla işaretlenir. */
const LATE_AFTER_MINUTES = 90

const ALL = 'all'

export default function TablesPage() {
  const tables = useTables()
  const openOrders = useOpenOrders()
  const openOrder = useOrderMutation()
  const navigate = useNavigate()
  const now = useNow()
  const [area, setArea] = useState(ALL)
  const [packageOpen, setPackageOpen] = useState(false)
  const reservations = useReservations(toDateInput(new Date(now)))
  // Bugünkü, henüz gelmemiş rezervasyonlar masa kartında görünür (en yakını).
  const booked = (reservations.data ?? []).filter((r) => r.status === 'Booked')
  const reservedAt = new Map<number, string>()
  for (const r of booked) if (r.tableId && !reservedAt.has(r.tableId)) reservedAt.set(r.tableId, `Rezerve ${formatTime(r.at)} · ${r.name}`)

  if (tables.isPending) return <TablesSkeleton />
  if (tables.isError) return <p className="text-destructive">Masalar yüklenemedi: {tables.error.message}</p>

  const groups = groupByArea(tables.data)
  const visibleGroups = area === ALL ? groups : groups.filter(([name]) => name === area)
  const occupiedCount = tables.data.filter((t) => t.openOrderId).length
  const packageOrders = (openOrders.data ?? []).filter((o) => o.channel !== 'DineIn')
  const openTotal =
    tables.data.reduce((sum, t) => sum + (t.openOrderTotal ?? 0), 0) + packageOrders.reduce((sum, o) => sum + o.total, 0)

  function openTable(table: Table) {
    if (table.openOrderId) return navigate(`/orders/${table.openOrderId}`)
    openOrder.mutate(() => orderApi.create('DineIn', table.id), { onSuccess: (order) => navigate(`/orders/${order.id}`) })
  }


  return (
    <div className="flex flex-col gap-5">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div className="flex flex-wrap gap-2">
          <Badge variant="outline" className="h-8 px-3 text-sm">
            Dolu <b className="ml-1">{occupiedCount} / {tables.data.length}</b>
          </Badge>
          <Badge variant="outline" className="h-8 px-3 text-sm">
            Açık hesap <b className="ml-1">{formatMoney(openTotal)}</b>
          </Badge>
        </div>
        <div className="flex gap-2">
          <Button size="lg" variant="outline" className="h-11 px-4" onClick={() => navigate('/reservations')}>
            <CalendarClock /> Rezervasyon{booked.length > 0 && <Badge className="ml-1">{booked.length}</Badge>}
          </Button>
          <Button size="lg" className="h-11 px-4" onClick={() => setPackageOpen(true)} disabled={openOrder.isPending}>
            <ShoppingBag /> Paket sipariş
          </Button>
        </div>
      </div>

      {groups.length > 1 && (
        <ToggleGroup
          type="single"
          variant="outline"
          value={area}
          onValueChange={(value) => value && setArea(value)}
          className="no-scrollbar justify-start overflow-x-auto"
        >
          <ToggleGroupItem value={ALL} className="h-10 px-4 data-[state=on]:bg-foreground data-[state=on]:text-background">
            Tümü
          </ToggleGroupItem>
          {groups.map(([name]) => (
            <ToggleGroupItem key={name} value={name} className="h-10 px-4 data-[state=on]:bg-foreground data-[state=on]:text-background">
              {name}
            </ToggleGroupItem>
          ))}
        </ToggleGroup>
      )}

      {tables.data.length === 0 && (
        <p className="rounded-xl border bg-card p-8 text-center text-muted-foreground">
          Henüz masa yok. "Menü ve Masalar" sayfasından ekleyebilirsiniz.
        </p>
      )}

      {visibleGroups.map(([name, areaTables]) => (
        <section key={name} className="flex flex-col gap-3">
          <h2 className="flex items-baseline gap-2 font-semibold">
            {name}
            <span className="text-sm font-normal text-muted-foreground">
              {areaTables.filter((t) => t.openOrderId).length} dolu
            </span>
          </h2>
          <TileGrid>
            {areaTables.map((table) => (
              <Tile
                key={table.id}
                title={table.name}
                subtitle={table.openOrderId ? undefined : reservedAt.get(table.id)}
                amount={table.openOrderId ? table.openOrderTotal ?? 0 : null}
                openedAt={table.openedAt}
                now={now}
                disabled={openOrder.isPending}
                onClick={() => openTable(table)}
              />
            ))}
          </TileGrid>
        </section>
      ))}

      {packageOrders.length > 0 && (
        <section className="flex flex-col gap-3">
          <h2 className="font-semibold">Paket siparişler</h2>
          <TileGrid>
            {packageOrders.map((order) => (
              <Tile
                key={order.id}
                title={order.customerName ?? `${order.channel === 'Trendyol' ? 'Trendyol' : 'Paket'} #${order.id}`}
                subtitle={order.courierName ? `Yolda · ${order.courierName}` : undefined}
                amount={order.total}
                openedAt={order.openedAt}
                now={now}
                onClick={() => navigate(`/orders/${order.id}`)}
              />
            ))}
          </TileGrid>
        </section>
      )}
      <PackageOrderDialog open={packageOpen} onClose={() => setPackageOpen(false)} />
    </div>
  )
}

function TileGrid({ children }: { children: ReactNode }) {
  return <div className="grid grid-cols-2 gap-3 sm:grid-cols-[repeat(auto-fill,minmax(160px,1fr))]">{children}</div>
}

/** Masa / paket kartı. amount null ise masa boştur. */
function Tile({
  title,
  subtitle,
  amount,
  openedAt,
  now,
  disabled,
  onClick,
}: {
  title: string
  subtitle?: string
  amount: number | null
  openedAt: string | null
  now: number
  disabled?: boolean
  onClick: () => void
}) {
  const occupied = amount !== null
  const late = occupied && openedAt !== null && minutesSince(openedAt, now) >= LATE_AFTER_MINUTES

  return (
    <button
      onClick={onClick}
      disabled={disabled}
      className={cn(
        'flex min-h-28 flex-col items-start justify-between rounded-xl border bg-card p-4 text-left shadow-xs transition active:scale-[0.98] disabled:opacity-60',
        occupied && 'border-occupied-foreground/40 bg-occupied',
        late && 'border-destructive/40 bg-destructive/5',
      )}
    >
      <span className="w-full min-w-0">
        <span className="block truncate text-base font-semibold">{title}</span>
        {subtitle && <span className="block truncate text-xs text-muted-foreground">{subtitle}</span>}
      </span>
      {occupied ? (
        <>
          <span className="text-xl font-bold">{formatMoney(amount)}</span>
          <span className={cn('flex items-center gap-1 text-sm text-occupied-foreground', late && 'text-destructive')}>
            <Clock className="size-3.5" /> {formatElapsed(openedAt!, now)}
          </span>
        </>
      ) : (
        <span className="flex items-center gap-1.5 text-sm text-muted-foreground">
          <span className="size-2 rounded-full bg-success" /> Boş
        </span>
      )}
    </button>
  )
}

function TablesSkeleton() {
  return (
    <div className="grid grid-cols-2 gap-3 sm:grid-cols-[repeat(auto-fill,minmax(160px,1fr))]">
      {Array.from({ length: 8 }, (_, i) => (
        <Skeleton key={i} className="h-28 rounded-xl" />
      ))}
    </div>
  )
}

function groupByArea(tables: Table[]): [string, Table[]][] {
  const groups = new Map<string, Table[]>()
  for (const table of tables) {
    const area = table.area || 'Diğer'
    groups.set(area, [...(groups.get(area) ?? []), table])
  }
  return [...groups]
}
