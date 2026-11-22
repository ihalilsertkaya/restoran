import { useMutation, useQueryClient } from '@tanstack/react-query'
import { toast } from 'sonner'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { Card } from '@/components/ui/card'
import { api } from '../../api/client'
import { keys, useTrendyolMenu } from '../../api/queries'
import type { MenuMatch, TrendyolMenu as Menu } from '../../api/types'
import { formatMoney } from '../../format'

/**
 * Menüyü Trendyol tutar (API'den ürün oluşturulamaz). Burada ürünlerimizi Trendyol ürünleriyle eşleştirir,
 * "tükendi" durumunu ve fiyatı Trendyol'a göndeririz.
 */
export default function TrendyolMenu() {
  const menu = useTrendyolMenu()
  const queryClient = useQueryClient()
  const reload = () => queryClient.invalidateQueries({ queryKey: [...keys.trendyol, 'menu'] })

  const autoMatch = useMutation({
    mutationFn: () => api.post<Menu>('/trendyol/menu/auto-match'),
    onSuccess: (data) => {
      queryClient.setQueryData([...keys.trendyol, 'menu'], data)
      toast.success(`${data.matches.filter((m) => m.trendyolProductId).length} ürün eşleşti`)
    },
  })
  const availability = useMutation({
    mutationFn: () => api.post<{ changed: number }>('/trendyol/menu/sync-availability'),
    onSuccess: (r) => {
      toast.success(r.changed === 0 ? 'Tükendi durumları zaten aynı' : `${r.changed} ürünün satış durumu Trendyol'a gönderildi`)
      reload()
    },
  })
  const prices = useMutation({
    mutationFn: () => api.post<{ count: number; batchId: string | null }>('/trendyol/menu/push-prices'),
    onSuccess: (r) => {
      toast.success(r.count === 0 ? 'Fiyatlar zaten aynı' : `${r.count} ürünün fiyatı Trendyol'a gönderildi (işlem: ${r.batchId?.slice(0, 8)}…)`)
      reload()
    },
  })
  const setMap = useMutation({
    mutationFn: (body: { productId: number; trendyolProductId: number | null; trendyolName: string | null }) => api.put('/trendyol/menu/map', body),
    onSuccess: reload,
  })

  if (menu.isPending) return <p className="p-4 text-muted-foreground">Trendyol menüsü yükleniyor…</p>
  if (menu.isError) return <p className="p-4 text-destructive">{menu.error.message}</p>

  const { matches, trendyolProducts } = menu.data
  const usedIds = new Set(matches.map((m) => m.trendyolProductId).filter((id): id is number => id !== null))
  const unmappedCount = matches.filter((m) => m.trendyolProductId === null).length

  return (
    <div className="flex flex-col gap-4">
      <Card className="gap-3 p-4">
        <p className="text-sm text-muted-foreground">
          Ürünleri eşleştirin; sonra bizde <b>tükendi</b> olan ürün Trendyol'da da kapanır (restoran açıkken 5 dakikada bir kendiliğinden gönderilir, Ayarlar → Trendyol'da açıksa).
          Fiyatlar sadece buradaki düğmeyle gönderilir.
        </p>
        <div className="flex flex-wrap gap-2">
          <Button className="h-11" onClick={() => autoMatch.mutate()} disabled={autoMatch.isPending}>
            Adı aynı olanları otomatik eşleştir
          </Button>
          <Button variant="outline" className="h-11" onClick={() => availability.mutate()} disabled={availability.isPending}>
            Tükendi durumunu gönder
          </Button>
          <Button variant="outline" className="h-11" onClick={() => prices.mutate()} disabled={prices.isPending}>
            Fiyatları gönder
          </Button>
        </div>
        {unmappedCount > 0 && <p className="text-sm text-muted-foreground">{unmappedCount} ürün eşleşmedi (Trendyol'da satılmayan ürünler eşleşmeden kalabilir).</p>}
      </Card>

      <Card className="gap-0 divide-y overflow-hidden py-0">
        {matches.map((m) => (
          <MatchRow
            key={m.productId}
            match={m}
            options={trendyolProducts.filter((p) => !usedIds.has(p.id) || p.id === m.trendyolProductId)}
            onChange={(id) => {
              const found = trendyolProducts.find((p) => p.id === id)
              setMap.mutate({ productId: m.productId, trendyolProductId: id, trendyolName: found?.name ?? null })
            }}
          />
        ))}
      </Card>
    </div>
  )
}

function MatchRow({ match: m, options, onChange }: { match: MenuMatch; options: { id: number; name: string }[]; onChange: (id: number | null) => void }) {
  const priceDiffers = m.trendyolPrice !== null && m.trendyolPrice !== m.productPrice
  const statusDiffers = m.trendyolActive !== null && m.trendyolActive !== m.productAvailable
  return (
    <div className="flex flex-wrap items-center gap-3 px-4 py-3">
      <div className="min-w-40 flex-1">
        <p className="font-medium">{m.productName}</p>
        <p className="text-sm text-muted-foreground">
          {formatMoney(m.productPrice)} {!m.productAvailable && <Badge variant="destructive">Tükendi</Badge>}
        </p>
      </div>
      <select
        className="h-11 min-w-48 flex-1 rounded-lg border bg-background px-2 text-base"
        value={m.trendyolProductId ?? ''}
        onChange={(e) => onChange(e.target.value ? Number(e.target.value) : null)}
        aria-label={`${m.productName} Trendyol ürünü`}
      >
        <option value="">— eşleşmedi —</option>
        {options.map((o) => (
          <option key={o.id} value={o.id}>
            {o.name}
          </option>
        ))}
      </select>
      <div className="flex w-44 flex-col text-xs text-muted-foreground">
        {m.trendyolPrice !== null && <span className={priceDiffers ? 'font-semibold text-destructive' : ''}>Trendyol fiyatı: {formatMoney(m.trendyolPrice)}</span>}
        {m.trendyolActive !== null && <span className={statusDiffers ? 'font-semibold text-destructive' : ''}>Trendyol'da: {m.trendyolActive ? 'satışta' : 'kapalı'}</span>}
      </div>
    </div>
  )
}
