import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { X } from 'lucide-react'
import { useState } from 'react'
import { toast } from 'sonner'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'
import { api } from '../../api/client'
import { useStock } from '../../api/queries'
import type { RecipeLine } from '../../api/types'
import { parseAmount } from '../../format'

interface Draft {
  stockItemId: number
  quantity: string
}

/** Ürünün bir adedinde kullanılan malzemeler. Ürün satılınca bu miktarlar stoktan düşer. */
export function RecipeEditor({ productId }: { productId: number }) {
  const stock = useStock()
  const recipe = useQuery({ queryKey: ['recipe', productId], queryFn: () => api.get<RecipeLine[]>(`/products/${productId}/recipe`) })
  if (!recipe.data || !stock.data) return null
  if (stock.data.length === 0)
    return <p className="rounded-xl border border-dashed px-4 py-3 text-sm text-muted-foreground">Reçete için önce Stok sayfasından malzeme ekleyin.</p>
  return <RecipeForm productId={productId} initial={recipe.data} />
}

function RecipeForm({ productId, initial }: { productId: number; initial: RecipeLine[] }) {
  const stock = useStock()
  const queryClient = useQueryClient()
  const [lines, setLines] = useState<Draft[]>(() => initial.map((l) => ({ stockItemId: l.stockItemId, quantity: String(l.quantity).replace('.', ',') })))
  const [dirty, setDirty] = useState(false)
  const items = (stock.data ?? []).filter((s) => s.isActive || lines.some((l) => l.stockItemId === s.id))
  const unused = items.filter((s) => !lines.some((l) => l.stockItemId === s.id))

  const save = useMutation({
    mutationFn: () =>
      api.put<RecipeLine[]>(`/products/${productId}/recipe`, {
        lines: lines.map((l) => ({ stockItemId: l.stockItemId, quantity: parseAmount(l.quantity) })).filter((l) => l.quantity > 0),
      }),
    onSuccess: (saved) => {
      queryClient.setQueryData(['recipe', productId], saved)
      void queryClient.invalidateQueries({ queryKey: ['stock'] })
      setDirty(false)
      toast.success('Reçete kaydedildi')
    },
  })

  function change(next: Draft[]) {
    setLines(next)
    setDirty(true)
  }

  return (
    <div className="flex flex-col gap-2 rounded-xl border p-3">
      <div>
        <Label>Reçete (1 porsiyon)</Label>
        <p className="text-xs text-muted-foreground">Ürün satılınca bu malzemeler stoktan düşer.</p>
      </div>
      {lines.map((line, i) => {
        const item = items.find((s) => s.id === line.stockItemId)
        return (
          <div key={line.stockItemId} className="flex items-center gap-2">
            <span className="min-w-0 flex-1 truncate">{item?.name ?? '?'}</span>
            <Input
              className="h-10 w-24 text-right"
              inputMode="decimal"
              aria-label={`${item?.name} miktarı`}
              value={line.quantity}
              onChange={(e) => change(lines.map((l, j) => (j === i ? { ...l, quantity: e.target.value } : l)))}
            />
            <span className="w-12 text-sm text-muted-foreground">{item?.unit}</span>
            <Button type="button" variant="ghost" size="icon" aria-label="Malzemeyi çıkar" onClick={() => change(lines.filter((_, j) => j !== i))}>
              <X />
            </Button>
          </div>
        )
      })}
      <div className="flex flex-wrap items-center gap-2">
        {unused.length > 0 && (
          <select
            aria-label="Malzeme ekle"
            className="h-10 min-w-0 flex-1 rounded-md border bg-background px-2"
            value=""
            onChange={(e) => e.target.value && change([...lines, { stockItemId: Number(e.target.value), quantity: '' }])}
          >
            <option value="">+ Malzeme ekle…</option>
            {unused.map((s) => (
              <option key={s.id} value={s.id}>
                {s.name} ({s.unit})
              </option>
            ))}
          </select>
        )}
        <Button type="button" variant={dirty ? 'default' : 'outline'} className="h-10" disabled={!dirty || save.isPending} onClick={() => save.mutate()}>
          Reçeteyi kaydet
        </Button>
      </div>
    </div>
  )
}
