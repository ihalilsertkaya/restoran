import { useState } from 'react'
import { DialogActions, ResponsiveDialog } from '@/components/ResponsiveDialog'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { orderApi, useOrderMutation } from '../../api/queries'
import type { Order } from '../../api/types'

/** Sık yazılan notlar; dokununca nota eklenir / çıkarılır. */
const QUICK_NOTES = ['Acılı', 'Acısız', 'Soğansız', 'Az pişmiş', 'İyi pişmiş', 'Sossuz', 'Buzsuz', 'Ayrı tabakta', 'Paket']

export function NoteDialog({ order, itemId, onClose }: { order: Order; itemId: number | null; onClose: () => void }) {
  const item = order.items.find((i) => i.id === itemId)
  return (
    <ResponsiveDialog
      open={itemId !== null}
      onOpenChange={(open) => !open && onClose()}
      title="Not"
      description={item ? `${item.quantity} × ${item.productName}` : undefined}
    >
      {item && <NoteForm orderId={order.id} itemId={item.id} initial={item.note ?? ''} onDone={onClose} />}
    </ResponsiveDialog>
  )
}

function NoteForm({ orderId, itemId, initial, onDone }: { orderId: number; itemId: number; initial: string; onDone: () => void }) {
  const mutation = useOrderMutation()
  const [note, setNote] = useState(initial)
  const parts = note.split(',').map((p) => p.trim()).filter(Boolean)

  function toggle(quick: string) {
    const next = parts.includes(quick) ? parts.filter((p) => p !== quick) : [...parts, quick]
    setNote(next.join(', '))
  }

  function save(value: string) {
    mutation.mutate(() => orderApi.changeItem(orderId, itemId, { note: value }), { onSuccess: onDone })
  }

  return (
    <>
      <div className="flex flex-wrap gap-2">
        {QUICK_NOTES.map((quick) => (
          <Button
            key={quick}
            variant={parts.includes(quick) ? 'default' : 'outline'}
            className="h-10 rounded-full px-4"
            onClick={() => toggle(quick)}
          >
            {quick}
          </Button>
        ))}
      </div>
      <Input className="h-12 text-base" placeholder="Ya da kendiniz yazın…" value={note} onChange={(e) => setNote(e.target.value)} />
      <DialogActions>
        <Button variant="outline" className="h-12 text-base" onClick={() => save('')} disabled={!initial || mutation.isPending}>
          Notu sil
        </Button>
        <Button className="h-12 text-base" onClick={() => save(note)} disabled={mutation.isPending}>
          Kaydet
        </Button>
      </DialogActions>
    </>
  )
}
