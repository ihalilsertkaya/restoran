import { useMutation, useQueryClient } from '@tanstack/react-query'
import { ChefHat } from 'lucide-react'
import { toast } from 'sonner'
import { Card } from '@/components/ui/card'
import { cn } from '@/lib/utils'
import { api } from '../../api/client'
import { keys, useKitchenMode, useKitchenOutput } from '../../api/queries'
import type { KitchenMode, KitchenOutput, KitchenSettings } from '../../api/types'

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

const OUTPUTS: { value: KitchenOutput; title: string; description: string }[] = [
  { value: 'Printer', title: 'Yazıcı', description: 'Mutfak yazıcısından fiş çıkar.' },
  { value: 'Screen', title: 'Mutfak ekranı', description: 'Siparişler mutfaktaki tablet/ekranda görünür, aşçı "Hazır" der. Yazıcı gerekmez.' },
  { value: 'Both', title: 'İkisi de', description: 'Hem fiş basılır hem ekrana düşer.' },
]

/** Mutfak fişinin nasıl çıkacağı (yalnızca yönetici değiştirir; garson ekranı buna göre davranır). */
export default function KitchenModeCard() {
  const queryClient = useQueryClient()
  const mode = useKitchenMode()
  const output = useKitchenOutput()
  const save = useMutation({
    mutationFn: (value: Partial<KitchenSettings>) =>
      api.put<KitchenSettings>('/settings/kitchen', { mode: mode.data, output: output.data, ...value }),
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
              onClick={() => !selected && save.mutate({ mode: m.value })}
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
      {mode.data !== 'Off' && (
        <>
          <h3 className="pt-2 text-sm font-medium">Mutfağa nereye gitsin?</h3>
          <div role="radiogroup" aria-label="Mutfak çıktısı" className="grid gap-2 sm:grid-cols-3">
            {OUTPUTS.map((o) => {
              const selected = output.data === o.value
              return (
                <button
                  key={o.value}
                  type="button"
                  role="radio"
                  aria-checked={selected}
                  disabled={save.isPending || !output.data}
                  onClick={() => !selected && save.mutate({ output: o.value })}
                  className={cn(
                    'flex flex-col gap-1 rounded-lg border p-3 text-left transition-colors hover:bg-muted/60 disabled:opacity-60',
                    selected && 'border-primary bg-primary/5 ring-1 ring-primary',
                  )}
                >
                  <span className="font-medium">{o.title}</span>
                  <span className="text-xs text-muted-foreground">{o.description}</span>
                </button>
              )
            })}
          </div>
          {output.data !== 'Printer' && <p className="text-xs text-muted-foreground">Mutfaktaki tablette bu programa giriş yapıp menüden "Mutfak"ı açın.</p>}
        </>
      )}
    </Card>
  )
}
