import { useQuery } from '@tanstack/react-query'
import { ImageOff, UtensilsCrossed } from 'lucide-react'
import { useSearchParams } from 'react-router'
import { cn } from '@/lib/utils'
import { formatMoney } from '../../format'

interface PublicMenu {
  restaurantName: string | null
  categories: {
    id: number
    name: string
    products: {
      id: number
      name: string
      price: number
      isAvailable: boolean
      imageUrl: string | null
      optionGroups: { name: string; options: { name: string; priceDelta: number }[] }[]
    }[]
  }[]
}

/** Müşterinin QR kodla açtığı menü (giriş gerektirmez, sadece görüntüleme). */
export default function QrMenuPage() {
  const [params] = useSearchParams()
  const table = params.get('masa')
  const menu = useQuery({
    queryKey: ['public-menu'],
    queryFn: async () => {
      const response = await fetch('/api/public/menu')
      if (response.status === 404) return null
      if (!response.ok) throw new Error(`Sunucu hatası (${response.status})`)
      return (await response.json()) as PublicMenu
    },
    refetchInterval: 5 * 60_000,
  })

  if (menu.isPending) return <p className="p-10 text-center text-muted-foreground">Menü yükleniyor…</p>
  if (menu.isError) return <p className="p-10 text-center text-destructive">Menü yüklenemedi. Restoranın Wi-Fi ağına bağlı olduğunuzdan emin olun.</p>
  if (menu.data === null) return <p className="p-10 text-center text-muted-foreground">QR menü şu an kapalı.</p>

  const { restaurantName, categories } = menu.data
  return (
    <div className="mx-auto min-h-dvh max-w-xl bg-background pb-10">
      <header className="flex flex-col items-center gap-1 px-4 pt-8 pb-4 text-center">
        <UtensilsCrossed className="size-7 text-primary" />
        <h1 className="text-2xl font-bold">{restaurantName ?? 'Menü'}</h1>
        {table && <p className="text-sm text-muted-foreground">{table}</p>}
      </header>
      <nav className="no-scrollbar sticky top-0 z-10 flex gap-2 overflow-x-auto border-b bg-background/95 px-4 py-2 backdrop-blur">
        {categories.map((c) => (
          <a key={c.id} href={`#k${c.id}`} className="shrink-0 rounded-full border px-4 py-1.5 text-sm font-medium whitespace-nowrap">
            {c.name}
          </a>
        ))}
      </nav>
      {categories.map((c) => (
        <section key={c.id} id={`k${c.id}`} className="scroll-mt-14 px-4 pt-6">
          <h2 className="mb-3 text-lg font-semibold">{c.name}</h2>
          <ul className="flex flex-col gap-3">
            {c.products.map((p) => (
              <li key={p.id} className={cn('flex gap-3 rounded-xl border bg-card p-3', !p.isAvailable && 'opacity-50')}>
                {p.imageUrl ? (
                  <img src={p.imageUrl} alt="" loading="lazy" className="size-20 shrink-0 rounded-lg object-cover" />
                ) : (
                  <div className="flex size-20 shrink-0 items-center justify-center rounded-lg bg-muted text-muted-foreground">
                    <ImageOff className="size-5" />
                  </div>
                )}
                <div className="flex min-w-0 flex-1 flex-col">
                  <div className="flex items-start justify-between gap-2">
                    <span className="font-medium">{p.name}</span>
                    <span className="shrink-0 font-semibold text-primary tabular-nums">{formatMoney(p.price)}</span>
                  </div>
                  {!p.isAvailable && <span className="text-sm font-medium text-destructive">Tükendi</span>}
                  {p.optionGroups.map((g) => (
                    <p key={g.name} className="text-xs text-muted-foreground">
                      {g.name}: {g.options.map((o) => (o.priceDelta ? `${o.name} (${o.priceDelta > 0 ? '+' : ''}${formatMoney(o.priceDelta)})` : o.name)).join(', ')}
                    </p>
                  ))}
                </div>
              </li>
            ))}
          </ul>
        </section>
      ))}
      <p className="px-4 pt-8 text-center text-xs text-muted-foreground">Sipariş için lütfen garsonu çağırın.</p>
    </div>
  )
}
