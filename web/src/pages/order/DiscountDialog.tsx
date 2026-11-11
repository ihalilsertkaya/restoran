import { useState } from 'react'
import { DialogActions, ResponsiveDialog } from '@/components/ResponsiveDialog'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'
import { Separator } from '@/components/ui/separator'
import { ToggleGroup, ToggleGroupItem } from '@/components/ui/toggle-group'
import { orderApi, useOrderMutation } from '../../api/queries'
import type { DiscountKind, Order } from '../../api/types'
import { formatMoney, parseAmount } from '../../format'

const QUICK_PERCENTS = [5, 10, 15, 20, 25, 50]

export function DiscountDialog({ order, open, onClose }: { order: Order; open: boolean; onClose: () => void }) {
  return (
    <ResponsiveDialog open={open} onOpenChange={(o) => !o && onClose()} title="İndirim">
      <DiscountForm order={order} onClose={onClose} />
    </ResponsiveDialog>
  )
}

function DiscountForm({ order, onClose }: { order: Order; onClose: () => void }) {
  const mutation = useOrderMutation()
  const [kind, setKind] = useState<DiscountKind>(order.discountKind ?? 'Percent')
  const [value, setValue] = useState(order.discountKind ? String(order.discountValue) : '')

  const parsed = parseAmount(value || '0')
  const valid = parsed >= 0 && (kind === 'Percent' ? parsed <= 100 : parsed <= order.subtotal)
  const discount = !valid ? 0 : kind === 'Percent' ? Math.round(order.subtotal * parsed) / 100 : parsed

  const run = (action: () => Promise<Order>) => mutation.mutate(action, { onSuccess: onClose })

  return (
    <>
      <ToggleGroup
        type="single"
        variant="outline"
        value={kind}
        onValueChange={(v) => v && setKind(v as DiscountKind)}
        className="grid w-full grid-cols-2"
      >
        <ToggleGroupItem value="Percent" className="h-12 text-base data-[state=on]:bg-primary data-[state=on]:text-primary-foreground">
          Yüzde (%)
        </ToggleGroupItem>
        <ToggleGroupItem value="Amount" className="h-12 text-base data-[state=on]:bg-primary data-[state=on]:text-primary-foreground">
          Tutar (₺)
        </ToggleGroupItem>
      </ToggleGroup>

      {kind === 'Percent' && (
        <div className="grid grid-cols-3 gap-2">
          {QUICK_PERCENTS.map((p) => (
            <Button key={p} variant={parsed === p ? 'default' : 'outline'} className="h-12 text-base" onClick={() => setValue(String(p))}>
              %{p}
            </Button>
          ))}
        </div>
      )}

      <div className="flex flex-col gap-2">
        <Label htmlFor="discount-value">{kind === 'Percent' ? 'Ya da yüzde yazın' : 'İndirim tutarı'}</Label>
        <Input
          id="discount-value"
          inputMode="decimal"
          className="h-14 text-2xl font-bold"
          placeholder={kind === 'Percent' ? '10' : '50'}
          value={value}
          onChange={(e) => setValue(e.target.value)}
          aria-invalid={!valid}
        />
        {!valid && <p className="text-sm text-destructive">Geçersiz değer.</p>}
      </div>

      <dl className="grid grid-cols-[1fr_auto] gap-y-1 rounded-xl bg-muted px-4 py-3 text-sm">
        <dt className="text-muted-foreground">Ara toplam</dt>
        <dd className="text-right tabular-nums">{formatMoney(order.subtotal)}</dd>
        <dt className="text-success">İndirim</dt>
        <dd className="text-right text-success tabular-nums">−{formatMoney(discount)}</dd>
        <Separator className="col-span-2 my-1" />
        <dt className="text-base font-bold">Yeni toplam</dt>
        <dd className="text-right text-base font-bold tabular-nums">{formatMoney(order.subtotal - discount)}</dd>
      </dl>

      <DialogActions>
        {order.discountKind ? (
          <Button variant="destructive" className="h-12 text-base" onClick={() => run(() => orderApi.removeDiscount(order.id))}>
            İndirimi kaldır
          </Button>
        ) : (
          <Button variant="outline" className="h-12 text-base" onClick={onClose}>
            Vazgeç
          </Button>
        )}
        <Button
          className="h-12 text-base"
          onClick={() => run(() => orderApi.applyDiscount(order.id, kind, parsed))}
          disabled={!valid || parsed === 0 || mutation.isPending}
        >
          Uygula
        </Button>
      </DialogActions>
    </>
  )
}
