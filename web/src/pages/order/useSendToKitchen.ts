import { toast } from 'sonner'
import { orderApi, useOrderMutation } from '../../api/queries'
import type { Order } from '../../api/types'

/**
 * Mutfağa gönder: sadece gönderilmemiş ürünler (ve gönderildikten sonra iptal edilenler) basılır.
 * Sipariş işlemleriyle aynı sıradan gider; az önce dokunulan ürünler de fişe dahil olur.
 */
export function useSendToKitchen(orderId: number) {
  const mutation = useOrderMutation()

  function send(onSent?: (order: Order) => void, onFailed?: () => void) {
    mutation.mutate(() => orderApi.sendToKitchen(orderId), {
      onSuccess: (order) => {
        toast.success('Mutfağa gönderildi')
        onSent?.(order)
      },
      onError: () => onFailed?.(),
    })
  }

  return { send, isPending: mutation.isPending }
}

/** "3 yeni" ya da "1 iptal" gibi kısa özet (buton etiketi için). */
export function kitchenSummary(order: Order) {
  if (order.unsentCount > 0) return `${order.unsentCount} yeni`
  const cancelled = order.items.reduce((sum, i) => sum + Math.max(0, -i.kitchenDelta), 0)
  return `${cancelled} iptal`
}
