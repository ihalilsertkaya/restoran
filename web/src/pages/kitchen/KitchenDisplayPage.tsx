import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Check, Maximize, Undo2 } from 'lucide-react'
import { useEffect, useRef } from 'react'
import { Button } from '@/components/ui/button'
import { cn } from '@/lib/utils'
import { api } from '../../api/client'
import type { KitchenTicket } from '../../api/types'
import { formatTime, minutesSince, useNow } from '../../format'

const LATE_MINUTES = 15
const WARN_MINUTES = 8

/** Kısa uyarı sesi; yeni fiş gelince çalar. */
function chime() {
  try {
    const context = new AudioContext()
    const oscillator = context.createOscillator()
    const gain = context.createGain()
    oscillator.frequency.value = 988
    gain.gain.setValueAtTime(0.25, context.currentTime)
    gain.gain.exponentialRampToValueAtTime(0.001, context.currentTime + 0.4)
    oscillator.connect(gain).connect(context.destination)
    oscillator.start()
    oscillator.stop(context.currentTime + 0.4)
  } catch {
    // Ses çalınamazsa ekran yine çalışır.
  }
}

/** Mutfak ekranı: bekleyen fişler soldan sağa eskiden yeniye; aşçı "Hazır"a basınca düşer. */
export default function KitchenDisplayPage() {
  const queryClient = useQueryClient()
  const now = useNow(15_000)
  const tickets = useQuery({
    queryKey: ['kitchen-tickets'],
    queryFn: () => api.get<KitchenTicket[]>('/kitchen/tickets'),
    refetchInterval: 5_000,
    refetchIntervalInBackground: true,
  })
  const setReady = useMutation({
    mutationFn: ({ id, ready }: { id: number; ready: boolean }) => api.post<KitchenTicket>(`/kitchen/tickets/${id}/${ready ? 'ready' : 'recall'}`),
    onSuccess: () => void queryClient.invalidateQueries({ queryKey: ['kitchen-tickets'] }),
  })

  const waiting = (tickets.data ?? []).filter((t) => !t.readyAt)
  const ready = (tickets.data ?? []).filter((t) => t.readyAt).reverse()

  const lastMax = useRef<number | null>(null)
  useEffect(() => {
    if (!tickets.data) return
    const max = Math.max(0, ...tickets.data.map((t) => t.id))
    if (lastMax.current !== null && max > lastMax.current) chime()
    lastMax.current = max
  }, [tickets.data])

  return (
    <div className="flex flex-col gap-4">
      <div className="flex items-center justify-between gap-2">
        <h1 className="text-xl font-semibold">
          Mutfak <span className="text-muted-foreground">· {waiting.length} bekliyor</span>
        </h1>
        <Button variant="outline" className="h-10" onClick={() => void document.documentElement.requestFullscreen?.()}>
          <Maximize /> Tam ekran
        </Button>
      </div>
      {tickets.isError && <p className="text-destructive">Bağlantı sorunu: {tickets.error.message}</p>}
      {tickets.data && waiting.length === 0 && (
        <p className="rounded-xl border border-dashed p-16 text-center text-lg text-muted-foreground">Bekleyen sipariş yok.</p>
      )}
      <div className="grid grid-cols-[repeat(auto-fill,minmax(250px,1fr))] items-start gap-3">
        {waiting.map((t) => {
          const minutes = minutesSince(t.createdAt, now)
          return (
            <article
              key={t.id}
              className={cn(
                'flex flex-col overflow-hidden rounded-xl border-2 bg-card shadow-sm',
                minutes >= LATE_MINUTES ? 'border-destructive' : minutes >= WARN_MINUTES ? 'border-amber-500' : 'border-border',
              )}
            >
              <header
                className={cn(
                  'flex items-baseline justify-between gap-2 px-3 py-2',
                  minutes >= LATE_MINUTES ? 'bg-destructive text-white' : minutes >= WARN_MINUTES ? 'bg-amber-500 text-white' : 'bg-muted',
                )}
              >
                <span className="truncate text-lg font-bold">{t.title}</span>
                <span className="shrink-0 font-semibold tabular-nums">{minutes} dk</span>
              </header>
              <div className="px-3 pt-1 text-xs text-muted-foreground">
                {formatTime(t.createdAt)}
                {t.waiter && ` · ${t.waiter}`}
              </div>
              {t.note && <p className="mx-3 mt-2 rounded bg-amber-100 px-2 py-1 text-sm font-semibold text-amber-950">{t.note}</p>}
              <ul className="flex flex-col gap-1.5 px-3 py-2">
                {t.lines.map((l, i) => (
                  <li key={i} className={cn(l.quantity < 0 && 'rounded bg-destructive/10 px-1 text-destructive line-through decoration-2')}>
                    <span className="text-lg font-bold">
                      {l.quantity < 0 ? `İPTAL ${-l.quantity}` : l.quantity} × {l.productName}
                    </span>
                    {l.options && <span className="block pl-4 text-sm font-medium">+ {l.options}</span>}
                    {l.note && <span className="block pl-4 text-sm font-semibold text-amber-700">» {l.note}</span>}
                  </li>
                ))}
              </ul>
              <Button className="m-3 mt-auto h-12 text-base" disabled={setReady.isPending} onClick={() => setReady.mutate({ id: t.id, ready: true })}>
                <Check /> Hazır
              </Button>
            </article>
          )
        })}
      </div>
      {ready.length > 0 && (
        <section className="flex flex-col gap-2 pt-4">
          <h2 className="text-sm font-medium text-muted-foreground">Son hazırlananlar (15 dk)</h2>
          <div className="flex flex-wrap gap-2">
            {ready.map((t) => (
              <Button key={t.id} variant="outline" size="sm" onClick={() => setReady.mutate({ id: t.id, ready: false })} title="Ekrana geri al">
                <Undo2 /> {t.title} · {formatTime(t.readyAt!)}
              </Button>
            ))}
          </div>
        </section>
      )}
    </div>
  )
}
