import { ChefHat } from 'lucide-react'
import { DialogActions, ResponsiveDialog } from '@/components/ResponsiveDialog'
import { Button } from '@/components/ui/button'
import type { Order } from '../../api/types'
import { useSendToKitchen } from './useSendToKitchen'

/** Mutfağa gönderilmemiş değişiklik varken masadan çıkılmak istenirse. */
export function LeaveDialog({ order, open, onClose, onLeave }: { order: Order; open: boolean; onClose: () => void; onLeave: () => void }) {
  const kitchen = useSendToKitchen(order.id)
  const changes = order.items.filter((i) => i.kitchenDelta !== 0)

  return (
    <ResponsiveDialog
      open={open}
      onOpenChange={(o) => !o && onClose()}
      title="Mutfağa gönderilmedi"
      description="Bu değişiklikler mutfağa henüz bildirilmedi."
    >
      <ul className="flex flex-col gap-1 rounded-xl bg-muted px-4 py-3">
        {changes.map((i) => (
          <li key={i.id} className={i.kitchenDelta < 0 ? 'text-destructive' : 'font-medium'}>
            {i.kitchenDelta > 0 ? `${i.kitchenDelta} × ${i.productName}` : `İptal: ${-i.kitchenDelta} × ${i.productName}`}
            {i.note && <span className="text-sm text-muted-foreground"> · {i.note}</span>}
          </li>
        ))}
      </ul>
      <DialogActions>
        <Button variant="outline" className="h-12 text-base" onClick={onLeave}>
          Göndermeden çık
        </Button>
        <Button className="h-12 text-base" onClick={() => kitchen.send(onLeave)} disabled={kitchen.isPending}>
          <ChefHat /> Gönder ve çık
        </Button>
      </DialogActions>
    </ResponsiveDialog>
  )
}
