import { toast } from 'sonner'
import { ResponsiveDialog } from '@/components/ResponsiveDialog'
import { Button } from '@/components/ui/button'
import { orderApi, useOrderMutation, useTables } from '../../api/queries'
import type { Order } from '../../api/types'

export function MoveTableDialog({ order, open, onClose }: { order: Order; open: boolean; onClose: () => void }) {
  const tables = useTables()
  const mutation = useOrderMutation()
  const freeTables = (tables.data ?? []).filter((t) => !t.openOrderId)

  function move(tableId: number, name: string) {
    mutation.mutate(() => orderApi.move(order.id, tableId), {
      onSuccess: () => {
        toast.success(`Adisyon ${name} masasına taşındı`)
        onClose()
      },
    })
  }

  return (
    <ResponsiveDialog open={open} onOpenChange={(o) => !o && onClose()} title="Masa taşı" description="Boş masalardan birini seçin">
      {freeTables.length === 0 ? (
        <p className="py-8 text-center text-muted-foreground">Boş masa yok.</p>
      ) : (
        <div className="grid grid-cols-3 gap-2 pb-2">
          {freeTables.map((t) => (
            <Button key={t.id} variant="outline" className="h-14 text-base" onClick={() => move(t.id, t.name)} disabled={mutation.isPending}>
              {t.name}
            </Button>
          ))}
        </div>
      )}
    </ResponsiveDialog>
  )
}
