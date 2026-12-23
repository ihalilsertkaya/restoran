import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { ArrowLeftRight, Ban, History, RotateCcw, Trash2 } from 'lucide-react'
import { useState, type FormEvent } from 'react'
import { toast } from 'sonner'
import { DialogActions, ResponsiveDialog } from '@/components/ResponsiveDialog'
import { Button } from '@/components/ui/button'
import { Label } from '@/components/ui/label'
import { api } from '../../api/client'
import type { Order, OrderAudit, Payment, PaymentMethod } from '../../api/types'
import { formatMoney, METHOD_LABELS } from '../../format'

/** Türü değiştirilebilen ödemeler (veresiye ve online hariç). */
const SWITCHABLE: PaymentMethod[] = ['Cash', 'Card', 'Iban']

type Correction =
  | { kind: 'remove'; payment: Payment }
  | { kind: 'method'; payment: Payment }
  | { kind: 'reopen' }
  | { kind: 'cancel' }

const auditKey = (orderId: number) => ['orders', orderId, 'audit'] as const

/** Satış detayında düzeltilebilir mi? Trendyol siparişleri ve iptal edilmişler hariç. */
const canCorrect = (o: Order) => o.channel !== 'Trendyol' && o.status !== 'Cancelled'

export function PaymentActions({ order, payment, onPick }: { order: Order; payment: Payment; onPick: (c: Correction) => void }) {
  if (!canCorrect(order)) return null
  return (
    <span className="flex shrink-0 gap-1">
      {SWITCHABLE.includes(payment.method) && (
        <Button
          type="button"
          variant="ghost"
          size="icon-sm"
          aria-label="Ödeme türünü değiştir"
          title="Ödeme türünü değiştir"
          onClick={() => onPick({ kind: 'method', payment })}
        >
          <ArrowLeftRight />
        </Button>
      )}
      <Button
        type="button"
        variant="ghost"
        size="icon-sm"
        className="text-destructive"
        aria-label="Ödemeyi sil"
        title="Ödemeyi sil"
        onClick={() => onPick({ kind: 'remove', payment })}
      >
        <Trash2 />
      </Button>
    </span>
  )
}

export function OrderActions({ order, onPick }: { order: Order; onPick: (c: Correction) => void }) {
  if (!canCorrect(order)) return null
  return (
    <div className="grid grid-cols-2 gap-2">
      {order.status === 'Paid' ? (
        <Button type="button" variant="outline" className="h-11" onClick={() => onPick({ kind: 'reopen' })}>
          <RotateCcw /> Yeniden aç
        </Button>
      ) : (
        <span />
      )}
      <Button type="button" variant="outline" className="h-11 text-destructive" onClick={() => onPick({ kind: 'cancel' })}>
        <Ban /> {order.paidAmount > 0 ? 'İptal et ve iade' : 'Siparişi iptal et'}
      </Button>
    </div>
  )
}

/** Düzeltme onayı: gerekçe zorunlu, işlem geçmişine yazılır. */
export function CorrectionDialog({ order, correction, onClose }: { order: Order; correction: Correction; onClose: () => void }) {
  const queryClient = useQueryClient()
  const [reason, setReason] = useState('')
  const firstOther = correction.kind === 'method' ? SWITCHABLE.find((m) => m !== correction.payment.method)! : 'Card'
  const [method, setMethod] = useState<PaymentMethod>(firstOther)

  const run = useMutation({
    mutationFn: () => {
      const body = { reason: reason.trim() }
      switch (correction.kind) {
        case 'remove':
          return api.post<Order>(`/orders/${order.id}/payments/${correction.payment.id}/remove`, body)
        case 'method':
          return api.post<Order>(`/orders/${order.id}/payments/${correction.payment.id}/method`, { ...body, method })
        case 'reopen':
          return api.post<Order>(`/orders/${order.id}/reopen`, body)
        case 'cancel':
          return api.post<Order>(`/orders/${order.id}/refund-cancel`, body)
      }
    },
    onSuccess: (updated) => {
      queryClient.setQueryData(['orders', order.id], updated)
      void queryClient.invalidateQueries({ queryKey: ['orders'] })
      void queryClient.invalidateQueries({ queryKey: ['sales'] })
      void queryClient.invalidateQueries({ queryKey: ['tables'] })
      toast.success(SUCCESS[correction.kind])
      onClose()
    },
  })

  const { title, description, confirm } = texts(order, correction)

  function submit(e: FormEvent) {
    e.preventDefault()
    run.mutate()
  }

  return (
    <ResponsiveDialog open onOpenChange={(open) => !open && onClose()} title={title} description={description}>
      <form className="flex flex-col gap-4" onSubmit={submit}>
        {correction.kind === 'method' && (
          <div className="flex flex-col gap-1.5">
            <Label>Yeni ödeme türü</Label>
            <div className="grid grid-cols-3 gap-2">
              {SWITCHABLE.filter((m) => m !== correction.payment.method).map((m) => (
                <Button key={m} type="button" variant={method === m ? 'default' : 'outline'} className="h-11" onClick={() => setMethod(m)}>
                  {METHOD_LABELS[m]}
                </Button>
              ))}
            </div>
          </div>
        )}
        <div className="flex flex-col gap-1.5">
          <Label htmlFor="correction-reason">Gerekçe</Label>
          <textarea
            id="correction-reason"
            className="min-h-20 rounded-md border border-input bg-transparent px-3 py-2 text-base shadow-xs focus-visible:border-ring focus-visible:ring-[3px] focus-visible:ring-ring/50 focus-visible:outline-none dark:bg-input/30"
            placeholder="Ör. Yanlışlıkla nakit seçildi, kartla ödendi"
            maxLength={300}
            value={reason}
            onChange={(e) => setReason(e.target.value)}
            autoFocus
          />
          <p className="text-xs text-muted-foreground">İşlem geçmişine kim yaptığı ve saatiyle birlikte kaydedilir.</p>
        </div>
        <DialogActions>
          <Button type="button" variant="outline" className="h-12" onClick={onClose}>
            Vazgeç
          </Button>
          <Button
            className="h-12"
            variant={correction.kind === 'method' || correction.kind === 'reopen' ? 'default' : 'destructive'}
            disabled={reason.trim().length < 3 || run.isPending}
          >
            {run.isPending ? 'Yapılıyor…' : confirm}
          </Button>
        </DialogActions>
      </form>
    </ResponsiveDialog>
  )
}

const SUCCESS: Record<Correction['kind'], string> = {
  remove: 'Ödeme silindi',
  method: 'Ödeme türü değiştirildi',
  reopen: 'Adisyon yeniden açıldı',
  cancel: 'Sipariş iptal edildi',
}

function texts(order: Order, c: Correction): { title: string; description: string; confirm: string } {
  switch (c.kind) {
    case 'remove':
      return {
        title: 'Ödemeyi sil',
        description:
          `${METHOD_LABELS[c.payment.method]} ${formatMoney(c.payment.amount)} ödeme silinecek.` +
          (order.status === 'Paid' ? ' Adisyon yeniden açılır ve bu tutar tekrar tahsil edilebilir.' : '') +
          (c.payment.method === 'Debt' ? ' Müşterinin cari hesabındaki borç da kaldırılır.' : ''),
        confirm: 'Ödemeyi sil',
      }
    case 'method':
      return {
        title: 'Ödeme türünü değiştir',
        description: `${formatMoney(c.payment.amount)} tutarındaki ${METHOD_LABELS[c.payment.method].toLocaleLowerCase('tr')} ödeme.`,
        confirm: 'Değiştir',
      }
    case 'reopen':
      return {
        title: 'Adisyonu yeniden aç',
        description: 'Alınan ödemeler yerinde kalır. Ürün ekleyip çıkarabilir, kalan tutarı tahsil edebilirsiniz.',
        confirm: 'Yeniden aç',
      }
    case 'cancel':
      return {
        title: order.paidAmount > 0 ? 'Siparişi iptal et ve iade et' : 'Siparişi iptal et',
        description:
          order.paidAmount > 0
            ? `Tüm ödemeler (${formatMoney(order.paidAmount)}) silinir ve sipariş iptal edilir. Parayı müşteriye iade etmeyi unutmayın.`
            : 'Sipariş iptal edilir ve satışlardan düşer.',
        confirm: 'İptal et',
      }
  }
}

/** Satışta yapılmış düzeltmelerin geçmişi. */
export function AuditHistory({ orderId }: { orderId: number }) {
  const audit = useQuery({ queryKey: auditKey(orderId), queryFn: () => api.get<OrderAudit[]>(`/orders/${orderId}/audit`) })
  if (!audit.data?.length) return null
  return (
    <div className="flex flex-col gap-2 border-t pt-3 text-sm">
      <p className="flex items-center gap-1.5 font-medium">
        <History className="size-4" /> İşlem geçmişi
      </p>
      <ul className="flex flex-col gap-2">
        {audit.data.map((a) => (
          <li key={a.id} className="rounded-md bg-muted p-2">
            <p>{a.detail}</p>
            <p className="text-muted-foreground">Gerekçe: {a.reason}</p>
            <p className="text-xs text-muted-foreground">
              {new Date(a.at).toLocaleString('tr-TR', { dateStyle: 'short', timeStyle: 'short' })}
              {a.user && ` · ${a.user}`}
            </p>
          </li>
        ))}
      </ul>
    </div>
  )
}

export type { Correction }
