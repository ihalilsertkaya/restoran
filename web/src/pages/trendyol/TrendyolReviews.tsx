import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Star } from 'lucide-react'
import { useState } from 'react'
import { toast } from 'sonner'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { Card } from '@/components/ui/card'
import { Input } from '@/components/ui/input'
import { api } from '../../api/client'
import { keys, useTrendyolReviews } from '../../api/queries'
import type { Review } from '../../api/types'
import { formatTime } from '../../format'

const ANSWER_STATUS: Record<string, string> = { WAITING_FOR_APPROVE: 'Onay bekliyor', APPROVED: 'Yayında', REJECTED: 'Reddedildi' }

/** Müşteri yorumları ve restoranın cevabı. Uber Eats'e geçen restoranlarda bu servis kapalıdır. */
export default function TrendyolReviews() {
  const reviews = useTrendyolReviews()
  if (reviews.isPending) return <p className="p-4 text-muted-foreground">Yorumlar yükleniyor…</p>
  if (reviews.isError) return <p className="p-4 text-destructive">{reviews.error.message}</p>
  if (!reviews.data.available) return <p className="rounded-xl border border-dashed p-6 text-center text-muted-foreground">{reviews.data.message}</p>
  if (reviews.data.items.length === 0) return <p className="rounded-xl border border-dashed p-6 text-center text-muted-foreground">Henüz yorum yok.</p>

  return (
    <div className="grid gap-3 lg:grid-cols-2">
      {reviews.data.items.map((r) => (
        <ReviewCard key={r.reviewId} review={r} />
      ))}
    </div>
  )
}

function ReviewCard({ review }: { review: Review }) {
  const queryClient = useQueryClient()
  const [text, setText] = useState('')
  const answer = useMutation({
    mutationFn: () => api.post(`/trendyol/reviews/${review.reviewId}/answer`, { text }),
    onSuccess: () => {
      toast.success('Cevabınız gönderildi (Trendyol onayından sonra yayınlanır)')
      queryClient.invalidateQueries({ queryKey: [...keys.trendyol, 'reviews'] })
    },
  })

  return (
    <Card className="gap-3 p-4">
      <div className="flex items-center justify-between">
        <p className="flex items-center gap-1 font-bold">
          <Star className="size-4 fill-yellow-400 text-yellow-400" /> {review.average?.toFixed(1) ?? '–'}
          <span className="ml-2 text-xs font-normal text-muted-foreground">
            Lezzet {review.flavor ?? '–'} · Servis {review.service ?? '–'} · Teslimat {review.delivery ?? '–'}
          </span>
        </p>
        {review.createdAt && <span className="text-xs text-muted-foreground">{formatTime(review.createdAt)}</span>}
      </div>
      {review.products.length > 0 && <p className="text-sm text-muted-foreground">{review.products.join(', ')}</p>}
      {review.comment ? <p>“{review.comment}”</p> : <p className="text-sm text-muted-foreground">Yorum yazılmamış, sadece puan.</p>}

      {review.answerText ? (
        <div className="rounded-lg bg-muted px-3 py-2 text-sm">
          <p className="mb-1 flex items-center gap-2 font-medium">
            Cevabınız <Badge variant="secondary">{ANSWER_STATUS[review.answerStatus ?? ''] ?? review.answerStatus}</Badge>
          </p>
          <p>{review.answerText}</p>
          {review.rejectReason && <p className="mt-1 text-destructive">Reddedilme nedeni: {review.rejectReason}</p>}
        </div>
      ) : (
        review.comment && (
          <div className="flex gap-2">
            <Input className="h-11 flex-1 text-base" placeholder="Cevap yazın…" value={text} onChange={(e) => setText(e.target.value)} maxLength={500} />
            <Button className="h-11" onClick={() => answer.mutate()} disabled={!text.trim() || answer.isPending}>
              Gönder
            </Button>
          </div>
        )
      )}
    </Card>
  )
}
