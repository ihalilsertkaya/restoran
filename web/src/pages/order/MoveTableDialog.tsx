import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Minus, Plus } from 'lucide-react'
import { useState } from 'react'
import { useNavigate } from 'react-router'
import { toast } from 'sonner'
import { DialogActions, ResponsiveDialog } from '@/components/ResponsiveDialog'
import { Button } from '@/components/ui/button'
import { cn } from '@/lib/utils'
import { api } from '../../api/client'
import { orderApi, useOrderMutation, useTables } from '../../api/queries'
import type { Order } from '../../api/types'

type Mode = 'move' | 'merge' | 'items'

const MODES: { value: Mode; label: string }[] = [
  { value: 'move', label: 'Masayı değiştir' },
  { value: 'merge', label: 'Birleştir' },
  { value: 'items', label: 'Ürün taşı' },
]

interface TransferResponse {
  target: Order
  source: Order | null
}

/** Masa değiştirme, başka masayla birleştirme ve seçilen ürünleri başka masaya taşıma. */
export function MoveTableDialog({ order, open, onClose }: { order: Order; open: boolean; onClose: () => void }) {
  const [mode, setMode] = useState<Mode>('move')
  const close = () => {
    setMode('move')
    onClose()
  }
  return (
    <ResponsiveDialog open={open} onOpenChange={(o) => !o && close()} title="Masa işlemleri">
      <div className="flex flex-col gap-4 pb-2">
        <div role="tablist" className="grid grid-cols-3 rounded-lg bg-muted p-1">
          {MODES.map((m) => (
            <button
              key={m.value}
              type="button"
              role="tab"
              aria-selected={mode === m.value}
              className={cn('h-9 rounded-md text-sm font-medium text-muted-foreground', mode === m.value && 'bg-background text-foreground shadow-sm')}
              onClick={() => setMode(m.value)}
            >
              {m.label}
            </button>
          ))}
        </div>
        {mode === 'move' && <MoveWhole order={order} onDone={close} />}
        {mode === 'merge' && <MergeWith order={order} onDone={close} />}
        {mode === 'items' && <MoveItems key={order.id} order={order} onDone={close} />}
      </div>
    </ResponsiveDialog>
  )
}

function TableGrid({
  tables,
  onPick,
  disabled,
  empty,
}: {
  tables: { id: number; name: string; busy?: boolean }[]
  onPick: (id: number, name: string) => void
  disabled: boolean
  empty: string
}) {
  if (tables.length === 0) return <p className="py-6 text-center text-muted-foreground">{empty}</p>
  return (
    <div className="grid grid-cols-3 gap-2">
      {tables.map((t) => (
        <Button key={t.id} variant="outline" className="h-14 flex-col gap-0 text-base" onClick={() => onPick(t.id, t.name)} disabled={disabled}>
          {t.name}
          {t.busy && <span className="text-xs font-normal text-muted-foreground">dolu</span>}
        </Button>
      ))}
    </div>
  )
}

function MoveWhole({ order, onDone }: { order: Order; onDone: () => void }) {
  const tables = useTables()
  const mutation = useOrderMutation()
  const free = (tables.data ?? []).filter((t) => !t.openOrderId)

  function move(tableId: number, name: string) {
    mutation.mutate(() => orderApi.move(order.id, tableId), {
      onSuccess: () => {
        toast.success(`Adisyon ${name} masasına taşındı`)
        onDone()
      },
    })
  }

  return (
    <>
      <p className="text-sm text-muted-foreground">Adisyonun tamamı seçilen boş masaya geçer.</p>
      <TableGrid tables={free} onPick={move} disabled={mutation.isPending} empty="Boş masa yok." />
    </>
  )
}

function useTransfer(order: Order, onDone: () => void) {
  const queryClient = useQueryClient()
  const navigate = useNavigate()
  return useMutation({
    mutationFn: (v: { url: string; body: unknown; tableName: string }) => api.post<TransferResponse>(v.url, v.body),
    onSuccess: (result, v) => {
      void queryClient.invalidateQueries({ queryKey: ['orders'] })
      void queryClient.invalidateQueries({ queryKey: ['tables'] })
      if (result.source) queryClient.setQueryData(['orders', order.id], result.source)
      toast.success(`${v.tableName} masasına taşındı`)
      onDone()
      // Bu adisyonda bir şey kalmadıysa hedef adisyona geçilir.
      if (!result.source) navigate(`/orders/${result.target.id}`, { replace: true })
    },
  })
}

function MergeWith({ order, onDone }: { order: Order; onDone: () => void }) {
  const tables = useTables()
  const transfer = useTransfer(order, onDone)
  const occupied = (tables.data ?? []).filter((t) => t.openOrderId && t.openOrderId !== order.id)

  return (
    <>
      <p className="text-sm text-muted-foreground">
        Bu adisyondaki tüm ürünler seçilen masanın adisyonuna eklenir ve bu masa boşalır. Mutfağa gitmiş ürünler tekrar basılmaz.
      </p>
      {order.paidAmount > 0 && <p className="text-sm text-destructive">Bu adisyondan ödeme alınmış; birleştirme yerine "Ürün taşı"yı kullanın.</p>}
      <TableGrid
        tables={occupied}
        onPick={(id, name) => transfer.mutate({ url: `/orders/${order.id}/merge`, body: { targetTableId: id }, tableName: name })}
        disabled={transfer.isPending || order.paidAmount > 0}
        empty="Birleştirilecek dolu masa yok."
      />
    </>
  )
}

function MoveItems({ order, onDone }: { order: Order; onDone: () => void }) {
  const tables = useTables()
  const transfer = useTransfer(order, onDone)
  const items = order.items.filter((i) => !i.isCancelled && i.quantity - i.settledQuantity > 0)
  const [picked, setPicked] = useState<Record<number, number>>({})
  const [step, setStep] = useState<'items' | 'table'>('items')
  const lines = Object.entries(picked)
    .filter(([, q]) => q > 0)
    .map(([id, q]) => ({ itemId: Number(id), quantity: q }))
  const targets = (tables.data ?? []).filter((t) => t.id !== order.tableId)

  const change = (id: number, max: number, delta: number) => setPicked((p) => ({ ...p, [id]: Math.min(max, Math.max(0, (p[id] ?? 0) + delta)) }))

  if (step === 'table')
    return (
      <>
        <p className="text-sm text-muted-foreground">Hangi masaya? Boş masa seçilirse yeni adisyon açılır.</p>
        <TableGrid
          tables={targets.map((t) => ({ id: t.id, name: t.name, busy: !!t.openOrderId }))}
          onPick={(id, name) => transfer.mutate({ url: `/orders/${order.id}/transfer`, body: { targetTableId: id, items: lines }, tableName: name })}
          disabled={transfer.isPending}
          empty="Başka masa yok."
        />
        <Button variant="outline" className="h-11" onClick={() => setStep('items')}>
          Geri
        </Button>
      </>
    )

  return (
    <>
      {items.length === 0 ? (
        <p className="py-6 text-center text-muted-foreground">Taşınabilecek ürün yok (ödenmiş ürünler taşınamaz).</p>
      ) : (
        <ul className="flex max-h-[45dvh] flex-col divide-y overflow-y-auto rounded-lg border">
          {items.map((i) => {
            const max = i.quantity - i.settledQuantity
            const q = picked[i.id] ?? 0
            return (
              <li key={i.id} className={cn('flex items-center gap-2 p-2', q > 0 && 'bg-primary/5')}>
                <span className="min-w-0 flex-1">
                  <span className="block truncate">{i.productName}</span>
                  <span className="text-xs text-muted-foreground">
                    {max} adet{i.options ? ` · ${i.options}` : ''}
                  </span>
                </span>
                <Button type="button" variant="outline" size="icon" aria-label="Azalt" onClick={() => change(i.id, max, -1)} disabled={q === 0}>
                  <Minus />
                </Button>
                <span className="w-6 text-center font-medium tabular-nums">{q}</span>
                <Button type="button" variant="outline" size="icon" aria-label="Artır" onClick={() => change(i.id, max, 1)} disabled={q >= max}>
                  <Plus />
                </Button>
              </li>
            )
          })}
        </ul>
      )}
      <DialogActions>
        <Button
          type="button"
          variant="outline"
          className="h-12"
          onClick={() => setPicked(Object.fromEntries(items.map((i) => [i.id, i.quantity - i.settledQuantity])))}
        >
          Tümünü seç
        </Button>
        <Button className="h-12" disabled={lines.length === 0} onClick={() => setStep('table')}>
          Masa seç ({lines.reduce((s, l) => s + l.quantity, 0)})
        </Button>
      </DialogActions>
    </>
  )
}
