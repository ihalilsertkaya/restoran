import { ArrowLeft, ChefHat, ChevronUp, Receipt, Wallet } from 'lucide-react'
import { useState } from 'react'
import { useNavigate, useParams } from 'react-router'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { Drawer, DrawerContent, DrawerDescription, DrawerHeader, DrawerTitle } from '@/components/ui/drawer'
import { Skeleton } from '@/components/ui/skeleton'
import { useKitchenMode, useOrder } from '../../api/queries'
import type { Order } from '../../api/types'
import { formatMoney, formatTime, useMediaQuery } from '../../format'
import { Bill } from './Bill'
import { DiscountDialog } from './DiscountDialog'
import { LeaveDialog } from './LeaveDialog'
import { MenuPicker } from './MenuPicker'
import { MoveTableDialog } from './MoveTableDialog'
import { NoteDialog } from './NoteDialog'
import { PaymentDialog } from './PaymentDialog'
import { kitchenSummary, useSendToKitchen } from './useSendToKitchen'

/** Ekranda aynı anda tek pencere açık olur; telefonda paneller üst üste binmez. */
export type OrderDialog =
  | { kind: 'bill' }
  | { kind: 'payment' }
  | { kind: 'discount' }
  | { kind: 'move' }
  | { kind: 'note'; itemId: number }
  | { kind: 'leave' }

const STATUS = {
  Open: { label: 'Açık', variant: 'secondary' },
  Paid: { label: 'Ödendi', variant: 'default' },
  Cancelled: { label: 'İptal', variant: 'destructive' },
} as const

export default function OrderPage() {
  const id = Number(useParams().id)
  const order = useOrder(id)
  const navigate = useNavigate()
  const isWide = useMediaQuery('(min-width: 1024px)')
  const [dialog, setDialog] = useState<OrderDialog | null>(null)
  const kitchen = useSendToKitchen(id)
  const kitchenMode = useKitchenMode()

  if (order.isPending) return <Skeleton className="m-4 h-[60dvh] rounded-xl" />
  if (order.isError) return <p className="p-4 text-destructive">Sipariş yüklenemedi: {order.error.message}</p>

  const o = order.data
  const count = itemCount(o)
  const close = () => setDialog(null)
  const isOpen = (kind: OrderDialog['kind']) => dialog?.kind === kind
  const leave = () => navigate('/')
  // Mutfağa bildirilmemiş değişiklik varken çıkılırsa: Elle modda sorulur, Otomatik modda kendiliğinden gönderilir.
  // (Kapalı modda sunucu değişiklikleri zaten bildirilmiş sayar.)
  const goBack = () => {
    if (!o.hasKitchenChanges) return leave()
    // Fiş basılamazsa (yazıcı kapalı vb.) yine sorulur; garson göndermeden de çıkabilir.
    if (kitchenMode.data === 'Auto') return kitchen.send(() => leave(), () => setDialog({ kind: 'leave' }))
    setDialog({ kind: 'leave' })
  }

  return (
    <div className={isWide ? '' : 'pb-24'}>
      <header className="sticky top-0 z-20 flex h-14 items-center gap-2 border-b bg-card pr-4 pl-1">
        <Button variant="ghost" size="icon-lg" onClick={goBack} aria-label="Masalara dön">
          <ArrowLeft className="size-5" />
        </Button>
        <div className="min-w-0 flex-1">
          <h1 className="truncate text-lg leading-tight font-semibold">{orderTitle(o)}</h1>
          <p className="text-xs text-muted-foreground">Açılış {formatTime(o.openedAt)}</p>
        </div>
        <Badge variant={STATUS[o.status].variant}>{STATUS[o.status].label}</Badge>
      </header>

      <div className="lg:grid lg:grid-cols-[minmax(0,1fr)_400px] lg:gap-4 lg:pr-4">
        <MenuPicker order={o} />
        {isWide && (
          <aside className="sticky top-[4.5rem] mt-4 h-[calc(100dvh-5.5rem)] overflow-hidden rounded-xl border bg-card shadow-xs">
            <Bill order={o} onOpen={setDialog} />
          </aside>
        )}
      </div>

      {!isWide && (
        <>
          <div className="pb-safe fixed inset-x-0 bottom-0 z-20 flex gap-2 border-t bg-card px-3 pt-3 shadow-[0_-4px_16px_rgb(0_0_0/0.06)]">
            <Button variant="outline" className="h-14 min-w-0 flex-1 justify-start gap-3 px-3" onClick={() => setDialog({ kind: 'bill' })}>
              {count > 0 ? (
                // key: adet değişince rozet yeniden oluşur ve kısa bir "pop" animasyonu oynar.
                <span
                  key={count}
                  className="flex h-8 min-w-8 shrink-0 animate-in items-center justify-center rounded-full bg-primary px-2 text-sm font-bold text-primary-foreground tabular-nums duration-300 zoom-in-50"
                >
                  {count}
                </span>
              ) : (
                <Receipt className="size-6 shrink-0 text-muted-foreground" />
              )}
              <span className="flex min-w-0 flex-1 flex-col items-start leading-tight">
                <span className="text-xs text-muted-foreground">{count > 0 ? `Adisyon · ${count} ürün` : 'Adisyon boş'}</span>
                <span className="truncate text-lg font-bold tabular-nums">{formatMoney(o.remaining)}</span>
              </span>
              <ChevronUp className="shrink-0 text-muted-foreground" />
            </Button>
            {/* Önce mutfağa gönder, sonra öde: ana buton sıradaki işi gösterir. */}
            {o.hasKitchenChanges ? (
              <Button
                className="h-14 shrink-0 flex-col gap-0 bg-occupied-foreground px-4 leading-tight hover:bg-occupied-foreground/90"
                onClick={() => kitchen.send()}
                disabled={kitchen.isPending}
              >
                <span className="flex items-center gap-1.5 text-base">
                  <ChefHat className="size-5" /> Gönder
                </span>
                <span className="text-xs opacity-90">{kitchenSummary(o)}</span>
              </Button>
            ) : (
              o.status === 'Open' &&
              o.remaining > 0 && (
                <Button className="h-14 shrink-0 px-5 text-base" onClick={() => setDialog({ kind: 'payment' })}>
                  <Wallet className="size-5" /> Öde
                </Button>
              )
            )}
          </div>

          <Drawer open={isOpen('bill')} onOpenChange={(open) => !open && close()}>
            <DrawerContent className="h-[88dvh]">
              <DrawerHeader className="text-left">
                <DrawerTitle>{orderTitle(o)} · Adisyon</DrawerTitle>
                <DrawerDescription className="sr-only">Adisyondaki ürünler ve işlemler</DrawerDescription>
              </DrawerHeader>
              <div className="min-h-0 flex-1">
                <Bill order={o} onOpen={setDialog} />
              </div>
            </DrawerContent>
          </Drawer>
        </>
      )}

      <PaymentDialog order={o} open={isOpen('payment')} onClose={close} />
      <DiscountDialog order={o} open={isOpen('discount')} onClose={close} />
      <MoveTableDialog order={o} open={isOpen('move')} onClose={close} />
      <NoteDialog order={o} itemId={dialog?.kind === 'note' ? dialog.itemId : null} onClose={close} />
      <LeaveDialog order={o} open={isOpen('leave')} onClose={close} onLeave={leave} />
    </div>
  )
}

function orderTitle(order: Order) {
  if (order.tableName) return order.tableName
  if (order.customerName) return `Paket #${order.id} · ${order.customerName}`
  return `${order.channel === 'Trendyol' ? 'Trendyol' : 'Paket'} #${order.id}`
}

const itemCount = (order: Order) =>
  order.items.filter((i) => !i.isCancelled).reduce((sum, i) => sum + i.quantity, 0)
