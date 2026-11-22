import { useMutation, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { toast } from 'sonner'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { Card } from '@/components/ui/card'
import { Input } from '@/components/ui/input'
import { api } from '../../api/client'
import { keys, useReasons, useTrendyolClaims } from '../../api/queries'
import type { Claim } from '../../api/types'
import { formatMoney, formatTime } from '../../format'

/** Müşteri iade talepleri: 4 saat içinde kabul veya gerekçeyle reddedilmelidir. */
export default function TrendyolClaims() {
  const claims = useTrendyolClaims()
  if (claims.isPending) return <p className="p-4 text-muted-foreground">İadeler yükleniyor…</p>
  if (claims.isError) return <p className="p-4 text-destructive">{claims.error.message}</p>
  if (!claims.data.available) return <p className="rounded-xl border border-dashed p-6 text-center text-muted-foreground">{claims.data.message}</p>
  if (claims.data.items.length === 0) return <p className="rounded-xl border border-dashed p-6 text-center text-muted-foreground">Bekleyen iade talebi yok.</p>

  return (
    <div className="grid gap-3 lg:grid-cols-2">
      {claims.data.items.map((c) => (
        <ClaimCard key={c.id} claim={c} />
      ))}
    </div>
  )
}

function ClaimCard({ claim }: { claim: Claim }) {
  const queryClient = useQueryClient()
  const reasons = useReasons('claim-reject-reasons')
  const [rejecting, setRejecting] = useState(false)
  const [reasonId, setReasonId] = useState<number | null>(null)
  const [note, setNote] = useState('')
  const ids = claim.items.map((i) => i.id)
  const done = () => queryClient.invalidateQueries({ queryKey: [...keys.trendyol, 'claims'] })

  const accept = useMutation({
    mutationFn: () => api.post(`/trendyol/claims/${claim.id}/accept`, { claimItemIds: ids }),
    onSuccess: () => {
      toast.success('İade kabul edildi')
      done()
    },
  })
  const reject = useMutation({
    mutationFn: () => api.post(`/trendyol/claims/${claim.id}/reject`, { claimItemIds: ids, reasonId, note: note || undefined }),
    onSuccess: () => {
      toast.success('İade reddedildi')
      done()
    },
  })

  return (
    <Card className="gap-3 p-4">
      <div className="flex items-start justify-between gap-2">
        <div>
          <p className="font-bold">Sipariş {claim.orderNumber}</p>
          {claim.createdAt && <p className="text-sm text-muted-foreground">{formatTime(claim.createdAt)} · 4 saat içinde yanıt verilmeli</p>}
        </div>
        <Badge variant="secondary">{claim.type === 'Manual' ? 'Kısmi iade' : 'Tam iade'}</Badge>
      </div>
      <ul className="flex flex-col divide-y rounded-lg border">
        {claim.items.map((item) => (
          <li key={item.id} className="px-3 py-2">
            <p className="flex justify-between font-medium">
              <span>{item.reason ?? 'İade'}</span>
              <span className="tabular-nums">{formatMoney(item.price)}</span>
            </p>
            {item.note && <p className="text-sm text-muted-foreground">“{item.note}”</p>}
            <div className="flex gap-2">
              {item.imageUrls.map((url) => (
                <a key={url} href={url} target="_blank" rel="noreferrer" className="text-sm text-primary underline">
                  Fotoğraf
                </a>
              ))}
            </div>
          </li>
        ))}
      </ul>
      <p className="text-sm text-muted-foreground">
        Toplam {formatMoney(claim.totalPrice)} · {claim.refundType === 'PRODUCT_RESEND' ? 'ürün telafisi' : 'para iadesi'}
      </p>

      {rejecting ? (
        <div className="flex flex-col gap-2">
          <select
            className="h-12 rounded-lg border bg-background px-3 text-base"
            value={reasonId ?? ''}
            onChange={(e) => setReasonId(e.target.value ? Number(e.target.value) : null)}
            aria-label="Reddetme nedeni"
          >
            <option value="">Reddetme nedeni seçin…</option>
            {(reasons.data ?? []).map((r) => (
              <option key={r.id} value={r.id}>
                {r.name}
              </option>
            ))}
          </select>
          <Input className="h-12 text-base" placeholder="Not (isteğe bağlı)" value={note} onChange={(e) => setNote(e.target.value)} maxLength={300} />
          <div className="grid grid-cols-2 gap-2">
            <Button variant="outline" className="h-12" onClick={() => setRejecting(false)}>
              Vazgeç
            </Button>
            <Button variant="destructive" className="h-12" disabled={reasonId === null || reject.isPending} onClick={() => reject.mutate()}>
              Reddet
            </Button>
          </div>
        </div>
      ) : (
        <div className="grid grid-cols-2 gap-2">
          <Button className="h-12 text-base" onClick={() => accept.mutate()} disabled={accept.isPending}>
            Kabul et
          </Button>
          <Button variant="outline" className="h-12 text-base text-destructive" onClick={() => setRejecting(true)}>
            Reddet
          </Button>
        </div>
      )}
    </Card>
  )
}
