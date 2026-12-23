import { ArrowRightLeft, Ban, ChefHat, Gift, MessageSquareText, Minus, Percent, Plus, Printer, Trash2, Wallet, X } from 'lucide-react'
import { useNavigate } from 'react-router'
import { useMutation } from '@tanstack/react-query'
import { toast } from 'sonner'
import { ConfirmButton } from '@/components/ConfirmButton'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { Separator } from '@/components/ui/separator'
import { cn } from '@/lib/utils'
import { orderApi, useOrderMutation } from '../../api/queries'
import type { Order, OrderItem } from '../../api/types'
import { useAuth } from '../../auth-context'
import { formatMoney, formatTime, METHOD_LABELS } from '../../format'
import { DeliveryPanel } from '../delivery/DeliveryPanel'
import type { OrderDialog } from './OrderPage'
import { kitchenSummary, useSendToKitchen } from './useSendToKitchen'

/** Adisyon: kalemler (kayar), altta toplamlar ve işlemler (sabit). */
export function Bill({ order, onOpen }: { order: Order; onOpen: (dialog: OrderDialog) => void }) {
  const mutation = useOrderMutation()
  const kitchen = useSendToKitchen(order.id)
  const navigate = useNavigate()
  const { isCashier } = useAuth()
  const isOpen = order.status === 'Open'
  const hasItems = order.items.some((i) => !i.isCancelled)
  const printBill = useMutation({
    mutationFn: () => orderApi.printBill(order.id),
    onSuccess: () => toast.success('Hesap fişi yazdırıldı'),
  })

  /** Sipariş iptal edilince mutfağa gönderilmiş ürünler için İPTAL fişi de basılır. */
  async function cancelAndNotifyKitchen() {
    const cancelled = await orderApi.cancel(order.id)
    if (!cancelled.hasKitchenChanges) return cancelled
    try {
      return await orderApi.sendToKitchen(order.id)
    } catch {
      toast.warning('Sipariş iptal edildi ama mutfağa iptal fişi basılamadı; mutfağa haber verin.')
      return cancelled
    }
  }

  function finish(action: () => Promise<Order>, message: string) {
    mutation.mutate(action, {
      onSuccess: () => {
        toast.success(message)
        navigate('/')
      },
    })
  }

  return (
    <div className="flex h-full flex-col">
      <div className="min-h-0 flex-1 overflow-y-auto px-4">
        {order.channel === 'Takeaway' && <DeliveryPanel order={order} />}
        {!hasItems && <p className="py-10 text-center text-muted-foreground">Menüden ürün seçin.</p>}
        <ul className="divide-y">
          {order.items.map((item) => (
            <BillItem key={item.id} order={order} item={item} onEditNote={() => onOpen({ kind: 'note', itemId: item.id })} />
          ))}
        </ul>
      </div>

      <div className="pb-safe flex flex-col gap-3 border-t bg-muted/40 px-4 pt-3">
        <Totals
          order={order}
          onRemoveDiscount={isCashier ? () => mutation.mutate(() => orderApi.removeDiscount(order.id)) : undefined}
        />

        {order.payments.length > 0 && (
          <ul className="text-xs text-muted-foreground">
            {order.payments.map((p) => (
              <li key={p.id}>
                {formatTime(p.paidAt)} · {METHOD_LABELS[p.method]} · {formatMoney(p.amount)}
                {p.takenBy && ` · ${p.takenBy}`}
              </li>
            ))}
          </ul>
        )}

        {order.hasKitchenChanges && (
          <Button
            className="h-12 bg-occupied-foreground text-base hover:bg-occupied-foreground/90"
            onClick={() => kitchen.send()}
            disabled={kitchen.isPending}
          >
            <ChefHat /> Mutfağa gönder · {kitchenSummary(order)}
          </Button>
        )}

        {isOpen && (
          <div className={cn('grid gap-2', isCashier && 'grid-cols-[auto_1fr]')}>
            {isCashier && (
              <Button variant="outline" className="h-12 px-4 text-base" onClick={() => onOpen({ kind: 'discount' })} disabled={!hasItems}>
                <Percent /> İndirim
              </Button>
            )}
            {hasItems && order.remaining === 0 ? (
              <Button className="h-12 text-base" onClick={() => finish(() => orderApi.close(order.id), 'Adisyon kapatıldı')}>
                Adisyonu kapat
              </Button>
            ) : (
              <Button className="h-12 text-base" onClick={() => onOpen({ kind: 'payment' })} disabled={!hasItems}>
                <Wallet /> Ödeme al · {formatMoney(order.remaining)}
              </Button>
            )}
          </div>
        )}

        {/* Butonlar sığmazsa alt satıra geçer (dar telefonda üst üste binmesin). */}
        <div className="flex flex-wrap gap-x-2 gap-y-1 *:grow">
          <Button variant="ghost" className="h-10" onClick={() => printBill.mutate()} disabled={!hasItems || printBill.isPending}>
            <Printer /> Hesap fişi
          </Button>
          {isOpen && order.channel === 'DineIn' && (
            <Button variant="ghost" className="h-10" onClick={() => onOpen({ kind: 'move' })}>
              <ArrowRightLeft /> Masa işlemleri
            </Button>
          )}
          {isOpen && isCashier && order.payments.length === 0 && (
            <ConfirmButton
              variant="ghost"
              className="h-10 text-destructive"
              confirmLabel="İptal edilsin mi?"
              onConfirm={() => finish(cancelAndNotifyKitchen, 'Sipariş iptal edildi')}
            >
              <Ban /> Siparişi iptal et
            </ConfirmButton>
          )}
        </div>
      </div>
    </div>
  )
}

function Totals({ order, onRemoveDiscount }: { order: Order; onRemoveDiscount?: () => void }) {
  const showSubtotal = order.discountAmount > 0 || order.complimentaryAmount > 0
  return (
    <dl className="grid grid-cols-[1fr_auto] gap-x-3 gap-y-1 text-sm">
      {showSubtotal && <Row label="Ara toplam" value={formatMoney(order.subtotal)} />}
      {order.complimentaryAmount > 0 && (
        <Row label={<><Gift className="size-3.5" /> İkram</>} value={formatMoney(order.complimentaryAmount)} className="text-gift" />
      )}
      {order.discountAmount > 0 && (
        <Row
          className="text-success"
          label={
            <>
              <Percent className="size-3.5" /> İndirim {order.discountKind === 'Percent' && `(%${order.discountValue})`}
              {order.status === 'Open' && onRemoveDiscount && (
                <Button variant="ghost" size="icon-xs" onClick={onRemoveDiscount} aria-label="İndirimi kaldır">
                  <X />
                </Button>
              )}
            </>
          }
          value={`−${formatMoney(order.discountAmount)}`}
        />
      )}
      {showSubtotal && <Separator className="col-span-2 my-1" />}
      <Row label="Toplam" value={formatMoney(order.total)} className="text-lg font-bold text-foreground" />
      {order.paidAmount > 0 && (
        <>
          <Row label="Ödenen" value={formatMoney(order.paidAmount)} />
          <Row label="Kalan" value={formatMoney(order.remaining)} className="text-base font-bold text-occupied-foreground" />
        </>
      )}
    </dl>
  )
}

function Row({ label, value, className }: { label: React.ReactNode; value: string; className?: string }) {
  return (
    <>
      <dt className={cn('flex items-center gap-1 text-muted-foreground', className)}>{label}</dt>
      <dd className={cn('text-right font-medium tabular-nums', className)}>{value}</dd>
    </>
  )
}

function BillItem({ order, item, onEditNote }: { order: Order; item: OrderItem; onEditNote: () => void }) {
  const mutation = useOrderMutation()
  const { isCashier } = useAuth()
  const editable = order.status === 'Open' && !item.isCancelled
  const change = (c: { quantityChange?: number; isComplimentary?: boolean }) =>
    mutation.mutate(() => orderApi.changeItem(order.id, item.id, c))

  return (
    <li className={cn('py-3', item.isCancelled && 'opacity-50')}>
      <div className="flex items-start justify-between gap-3">
        <div className="min-w-0">
          <p className={cn('font-medium', item.isCancelled && 'line-through')}>
            {item.quantity} × {item.productName}
          </p>
          <p className="flex flex-wrap items-center gap-1.5 text-xs text-muted-foreground">
            {formatMoney(item.unitPrice)} / adet{item.isCancelled && ' · İptal edildi'}
            {item.kitchenDelta > 0 && (
              <Badge className="h-5 bg-occupied text-occupied-foreground">+{item.kitchenDelta} mutfağa gidecek</Badge>
            )}
            {item.kitchenDelta < 0 && <Badge variant="destructive" className="h-5">Mutfağa iptal bildirilecek</Badge>}
            {item.settledQuantity > 0 && (
              <Badge className="h-5 bg-success text-white">
                {item.settledQuantity === item.quantity ? 'Ödendi' : `${item.settledQuantity} adet ödendi`}
              </Badge>
            )}
          </p>
          {item.options && <p className="mt-0.5 text-sm font-medium">+ {item.options}</p>}
          {item.note && <p className="mt-0.5 text-sm text-occupied-foreground italic">“{item.note}”</p>}
        </div>
        <div className="flex shrink-0 items-center gap-2 text-right font-semibold tabular-nums">
          {item.isComplimentary ? (
            <>
              <span className="text-sm font-normal text-muted-foreground line-through">{formatMoney(item.unitPrice * item.quantity)}</span>
              <Badge className="bg-gift text-white">İkram</Badge>
            </>
          ) : (
            formatMoney(item.lineTotal)
          )}
        </div>
      </div>

      {editable && (
        <div className="mt-2 flex items-center gap-1">
          <div className="mr-auto flex items-center rounded-lg border">
            <Button variant="ghost" size="icon-lg" onClick={() => change({ quantityChange: -1 })} disabled={item.quantity <= Math.max(1, item.settledQuantity)} aria-label="Azalt">
              <Minus />
            </Button>
            <span className="w-7 text-center font-bold tabular-nums">{item.quantity}</span>
            <Button variant="ghost" size="icon-lg" onClick={() => change({ quantityChange: 1 })} aria-label="Artır">
              <Plus />
            </Button>
          </div>
          <Button variant="ghost" size="icon-lg" onClick={onEditNote} aria-label="Not ekle">
            <MessageSquareText />
          </Button>
          {isCashier && (
            <Button
              variant="ghost"
              size="icon-lg"
              disabled={item.settledQuantity > 0}
              className={cn(item.isComplimentary && 'bg-gift/10 text-gift')}
              onClick={() => change({ isComplimentary: !item.isComplimentary })}
              aria-label={item.isComplimentary ? 'İkramı geri al' : 'İkram et'}
            >
              <Gift />
            </Button>
          )}
          <ConfirmButton
            variant="ghost"
            size="icon-lg"
            disabled={item.settledQuantity > 0}
            className="data-[variant=destructive]:w-auto data-[variant=destructive]:px-3"
            confirmLabel="İptal?"
            onConfirm={() => mutation.mutate(() => orderApi.cancelItem(order.id, item.id))}
            aria-label="Kalemi iptal et"
          >
            <Trash2 />
          </ConfirmButton>
        </div>
      )}
    </li>
  )
}
