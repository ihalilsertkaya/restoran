import { Minus, Plus } from 'lucide-react'
import { useState } from 'react'
import { DialogActions, ResponsiveDialog } from '@/components/ResponsiveDialog'
import { Button } from '@/components/ui/button'
import { cn } from '@/lib/utils'
import type { OptionGroup, Product } from '../../api/types'
import { formatMoney } from '../../format'

const MAX_QUANTITY = 20

/** Fiyat farkı etiketi: +₺25,00 / −₺60,00; farksızsa boş. */
const deltaLabel = (delta: number) => (delta === 0 ? '' : `${delta > 0 ? '+' : '−'}${formatMoney(Math.abs(delta))}`)

/** Seçenekli ürün eklenirken açılır: zorunlu gruplar seçilmeden "Ekle" açılmaz. */
export function OptionDialog({
  product,
  onClose,
  onAdd,
}: {
  product: Product | null
  onClose: () => void
  onAdd: (product: Product, optionIds: number[], quantity: number) => void
}) {
  return (
    <ResponsiveDialog
      open={product !== null}
      onOpenChange={(open) => !open && onClose()}
      title={product?.name ?? ''}
      description={product ? `${formatMoney(product.price)} · seçenekleri belirleyin` : undefined}
    >
      {/* key: her ürün için seçimler sıfırdan başlar. */}
      {product && <OptionForm key={product.id} product={product} onCancel={onClose} onAdd={onAdd} />}
    </ResponsiveDialog>
  )
}

function OptionForm({
  product,
  onCancel,
  onAdd,
}: {
  product: Product
  onCancel: () => void
  onAdd: (product: Product, optionIds: number[], quantity: number) => void
}) {
  const [picked, setPicked] = useState<Set<number>>(new Set())
  const [quantity, setQuantity] = useState(1)

  const all = product.optionGroups.flatMap((g) => g.options)
  const delta = all.filter((o) => picked.has(o.id)).reduce((sum, o) => sum + o.priceDelta, 0)
  const unitPrice = Math.max(0, product.price + delta)
  const missing = product.optionGroups.filter((g) => g.isRequired && !g.options.some((o) => picked.has(o.id)))

  function choose(group: OptionGroup, optionId: number) {
    setPicked((current) => {
      const next = new Set(current)
      if (next.has(optionId)) {
        next.delete(optionId)
      } else {
        if (!group.allowMultiple) group.options.forEach((o) => next.delete(o.id))
        next.add(optionId)
      }
      return next
    })
  }

  return (
    <>
      {product.optionGroups.map((group) => (
        <fieldset key={group.id} className="flex flex-col gap-2">
          <legend className="mb-1 flex w-full items-baseline justify-between gap-2">
            <span className="font-semibold">{group.name}</span>
            <span className={cn('text-xs', group.isRequired ? 'font-medium text-occupied-foreground' : 'text-muted-foreground')}>
              {group.isRequired ? 'Zorunlu' : 'İsteğe bağlı'}
              {group.allowMultiple && ' · birden fazla seçilebilir'}
            </span>
          </legend>
          <div className="flex flex-wrap gap-2">
            {group.options.map((option) => {
              const on = picked.has(option.id)
              return (
                <Button
                  key={option.id}
                  type="button"
                  variant={on ? 'default' : 'outline'}
                  aria-pressed={on}
                  className="h-12 rounded-xl px-4 text-base"
                  onClick={() => choose(group, option.id)}
                >
                  {option.name}
                  {option.priceDelta !== 0 && <span className={cn('text-sm', on ? 'opacity-90' : 'text-muted-foreground')}>{deltaLabel(option.priceDelta)}</span>}
                </Button>
              )
            })}
          </div>
        </fieldset>
      ))}

      <div className="flex items-center justify-between rounded-xl bg-muted px-4 py-2">
        <span className="font-medium">Adet</span>
        <div className="flex items-center rounded-lg border bg-background">
          <Button variant="ghost" size="icon-lg" onClick={() => setQuantity((q) => Math.max(1, q - 1))} disabled={quantity <= 1} aria-label="Azalt">
            <Minus />
          </Button>
          <span className="w-8 text-center text-lg font-bold tabular-nums">{quantity}</span>
          <Button variant="ghost" size="icon-lg" onClick={() => setQuantity((q) => Math.min(MAX_QUANTITY, q + 1))} disabled={quantity >= MAX_QUANTITY} aria-label="Artır">
            <Plus />
          </Button>
        </div>
      </div>

      <DialogActions>
        <Button variant="outline" className="h-12 text-base" onClick={onCancel}>
          Vazgeç
        </Button>
        <Button
          className="h-12 text-base"
          disabled={missing.length > 0}
          onClick={() => onAdd(product, [...picked], quantity)}
        >
          {missing.length > 0 ? `${missing[0].name} seçin` : `Ekle · ${formatMoney(unitPrice * quantity)}`}
        </Button>
      </DialogActions>
    </>
  )
}
