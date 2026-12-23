import { useMutation, useQueryClient } from '@tanstack/react-query'
import { ChefHat } from 'lucide-react'
import { toast } from 'sonner'
import { Card } from '@/components/ui/card'
import { cn } from '@/lib/utils'
import { api } from '../../api/client'
import { keys, useKitchenMode } from '../../api/queries'
import type { KitchenMode, KitchenSettings } from '../../api/types'

const MODES: { value: KitchenMode; title: string; description: string }[] = [
  {
    value: 'Off',
    title: 'Kapalı',
    description: 'Mutfak fişi hiç basılmaz, "Mutfağa gönder" düğmesi ve çıkarken sorulan soru görünmez.',
  },
  {
    value: 'Manual',
    title: 'Elle',
    description: 'Garson "Mutfağa gönder"e basar. Gönderilmemiş ürün varken adisyondan çıkılırsa sorulur.',
  },
  {
    value: 'Auto',
    title: 'Otomatik',
    description: 'Adisyondan çıkınca ve ödeme alınınca yeni ürünler kendiliğinden mutfağa basılır. Trendyol siparişi kabul edilince de basılır.',
  },
]

/** Mutfak fişinin nasıl çıkacağı (yalnızca yönetici değiştirir; garson ekranı buna göre davranır). */
export default function KitchenModeCard() {
  const queryClient = useQueryClient()
  const mode = useKitchenMode()
  const save = useMutation({
    mutationFn: (value: KitchenMode) => api.put<KitchenSettings>('/settings/kitchen', { mode: value }),
    onSuccess: (saved) => {
      queryClient.setQueryData(keys.kitchen, saved)
      void queryClient.invalidateQueries({ queryKey: ['orders'] })
      toast.success('Mutfak fişi ayarı kaydedildi')
    },
  })

  return (
    <Card className="gap-3 p-5">
      <div className="flex items-center gap-2">
        <ChefHat className="size-5 text-muted-foreground" />
        <h2 className="font-semibold">Mutfak fişi</h2>
      </div>
      <div role="radiogroup" aria-label="Mutfak fişi" className="grid gap-2 sm:grid-cols-3">
        {MODES.map((m) => {
          const selected = mode.data === m.value
          return (
            <button
              key={m.value}
              type="button"
              role="radio"
              aria-checked={selected}
              disabled={save.isPending || !mode.data}
              onClick={() => !selected && save.mutate(m.value)}
              className={cn(
                'flex flex-col gap-1 rounded-lg border p-3 text-left transition-colors hover:bg-muted/60 disabled:opacity-60',
                selected && 'border-primary bg-primary/5 ring-1 ring-primary',
              )}
            >
              <span className="font-medium">{m.title}</span>
              <span className="text-xs text-muted-foreground">{m.description}</span>
            </button>
          )
        })}
      </div>
    </Card>
  )
}
