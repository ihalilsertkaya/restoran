import { Minus, Plus, Search, X } from 'lucide-react'
import { useEffect, useRef, useState } from 'react'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { cn } from '@/lib/utils'
import { useMenu, useProductTaps } from '../../api/queries'
import { OptionDialog } from './OptionDialog'
import type { Category, Order, Product } from '../../api/types'
import { formatMoney } from '../../format'

/**
 * Menü tek bir kaydırılabilir liste: kategoriler başlıklar halinde alt alta.
 * Üstteki kategori çubuğu kaydırdıkça kendiliğinden ilerler, dokununca o bölüme atlar.
 */
export function MenuPicker({ order }: { order: Order }) {
  const menu = useMenu()
  const taps = useProductTaps(order.id)
  const [query, setQuery] = useState<string | null>(null)
  // Seçenekli (porsiyon, ekstra…) bir ürüne dokunulunca seçim penceresi açılır.
  const [choosing, setChoosing] = useState<Product | null>(null)
  const categories = (menu.data ?? []).filter((c) => c.products.length > 0)
  const activeId = useActiveSection(categories, query === null)

  if (menu.isPending) return <p className="p-4 text-muted-foreground">Menü yükleniyor…</p>
  if (menu.isError) return <p className="p-4 text-destructive">Menü yüklenemedi.</p>

  const isOpen = order.status === 'Open'
  const quantities = orderQuantities(order)
  const search = query?.trim().toLocaleLowerCase('tr') ?? ''
  const results = search
    ? categories.flatMap((c) => c.products).filter((p) => p.name.toLocaleLowerCase('tr').includes(search))
    : []

  const tile = (product: Product) => (
    <ProductTile
      key={product.id}
      product={product}
      quantity={(quantities.get(product.id) ?? 0) + (taps.pending[product.id] ?? 0)}
      disabled={!isOpen}
      hasOptions={product.optionGroups.length > 0}
      onAdd={() => {
        navigator.vibrate?.(10)
        if (product.optionGroups.length > 0) setChoosing(product)
        else taps.add(product.id)
      }}
      onRemove={() => taps.removeOne(product.id)}
    />
  )

  return (
    <section className="min-w-0">
      <div className="sticky top-14 z-10 flex items-center gap-2 border-b bg-background/95 px-4 py-2.5 backdrop-blur">
        {query === null ? (
          <>
            <div className="no-scrollbar flex flex-1 gap-2 overflow-x-auto">
              {categories.map((c) => (
                <CategoryChip key={c.id} category={c} active={c.id === activeId} />
              ))}
            </div>
            <Button variant="outline" size="icon-lg" className="size-10 shrink-0" onClick={() => setQuery('')} aria-label="Ürün ara">
              <Search />
            </Button>
          </>
        ) : (
          <>
            <div className="relative flex-1">
              <Search className="absolute top-1/2 left-3 size-4 -translate-y-1/2 text-muted-foreground" />
              <Input autoFocus className="h-10 pl-9 text-base" placeholder="Ürün ara" value={query} onChange={(e) => setQuery(e.target.value)} />
            </div>
            <Button variant="ghost" size="icon-lg" className="size-10" onClick={() => setQuery(null)} aria-label="Aramayı kapat">
              <X />
            </Button>
          </>
        )}
      </div>

      <div className="px-4 pb-6">
        {query !== null ? (
          <ProductList className="pt-4">
            {search && results.length === 0 && <p className="py-8 text-center text-muted-foreground">Eşleşen ürün yok.</p>}
            {results.map(tile)}
          </ProductList>
        ) : (
          categories.map((c) => (
            // Son bölüm ekran boyu kadar uzun tutulur ki ona atlanınca da en üste gelebilsin.
            <section
              key={c.id}
              id={sectionId(c.id)}
              data-category={c.id}
              className="menu-section scroll-mt-32 pt-5 last:min-h-[calc(100dvh-8rem)]"
            >
              <h3 className="mb-2.5 text-xs font-semibold tracking-wider text-muted-foreground uppercase">{c.name}</h3>
              <ProductList>{c.products.map(tile)}</ProductList>
            </section>
          ))
        )}
      </div>
      <OptionDialog
        product={choosing}
        onClose={() => setChoosing(null)}
        onAdd={(product, optionIds, quantity) => {
          taps.addWithOptions(product.id, optionIds, quantity)
          setChoosing(null)
        }}
      />
    </section>
  )
}

function ProductList({ children, className }: { children: React.ReactNode; className?: string }) {
  return <div className={cn('grid gap-2 sm:grid-cols-[repeat(auto-fill,minmax(170px,1fr))] sm:gap-3', className)}>{children}</div>
}

/** Telefonda satır (ad solda, ekle/adet sağda), geniş ekranda kart. */
function ProductTile({
  product,
  quantity,
  disabled,
  hasOptions,
  onAdd,
  onRemove,
}: {
  product: Product
  quantity: number
  disabled: boolean
  hasOptions: boolean
  onAdd: () => void
  onRemove: () => void
}) {
  const soldOut = !product.isAvailable
  const selected = quantity > 0

  return (
    <div
      className={cn(
        'relative flex overflow-hidden rounded-xl border bg-card transition sm:flex-col',
        selected && 'border-primary ring-1 ring-primary',
        soldOut && 'opacity-55',
      )}
    >
      <button
        onClick={onAdd}
        disabled={disabled || soldOut}
        className="flex min-h-16 min-w-0 flex-1 items-center gap-3 text-left active:bg-primary/5 sm:flex-col sm:items-stretch sm:gap-0"
      >
        {product.imageUrl && (
          <img
            src={product.imageUrl}
            alt=""
            loading="lazy"
            className="ml-2 size-12 shrink-0 rounded-lg object-cover sm:ml-0 sm:aspect-[4/3] sm:size-auto sm:w-full sm:rounded-none"
          />
        )}
        <span className={cn('flex min-w-0 flex-col gap-0.5 py-2.5 sm:gap-2 sm:p-3', !product.imageUrl && 'pl-4 sm:min-h-24 sm:justify-between')}>
          <span className="font-medium">{product.name}</span>
          {hasOptions && !soldOut && <span className="-mt-0.5 text-xs text-muted-foreground">Seçenekli</span>}
          <span className={cn('text-sm font-semibold text-primary', soldOut && 'text-destructive')}>
            {soldOut ? 'Tükendi' : formatMoney(product.price)}
          </span>
        </span>
      </button>

      {selected ? (
        <div className="flex shrink-0 animate-in items-center bg-primary text-primary-foreground duration-200 fade-in slide-in-from-right-4 sm:justify-between sm:slide-in-from-bottom-2">
          <QtyButton onClick={onRemove} disabled={disabled} label={`${product.name} bir azalt`}>
            <Minus />
          </QtyButton>
          <span key={quantity} className="min-w-6 animate-in text-center text-base font-bold tabular-nums duration-200 zoom-in-75">
            {quantity}
          </span>
          <QtyButton onClick={onAdd} disabled={disabled || soldOut} label={`${product.name} bir ekle`}>
            <Plus />
          </QtyButton>
        </div>
      ) : (
        !soldOut && (
          <button
            onClick={onAdd}
            disabled={disabled}
            aria-label={`${product.name} ekle`}
            className="mr-3 flex size-10 shrink-0 items-center justify-center self-center rounded-full bg-primary/10 text-primary active:bg-primary/20 sm:absolute sm:right-2 sm:bottom-2 sm:mr-0 sm:size-9"
          >
            <Plus className="size-5" />
          </button>
        )
      )}
    </div>
  )
}

function QtyButton({ children, label, ...props }: React.ComponentProps<'button'> & { label: string }) {
  return (
    <button
      aria-label={label}
      className="flex h-full min-h-11 w-12 items-center justify-center active:bg-black/15 disabled:opacity-40 [&_svg]:size-5"
      {...props}
    >
      {children}
    </button>
  )
}

function CategoryChip({ category, active }: { category: Category; active: boolean }) {
  const ref = useRef<HTMLButtonElement>(null)

  // Aktif kategori değişince çubukta görünür alana kaydır.
  useEffect(() => {
    if (active) ref.current?.scrollIntoView({ inline: 'center', block: 'nearest', behavior: 'smooth' })
  }, [active])

  return (
    <Button
      ref={ref}
      variant={active ? 'default' : 'outline'}
      className="h-10 shrink-0 rounded-full px-4 text-sm"
      onClick={() => document.getElementById(sectionId(category.id))?.scrollIntoView({ behavior: 'smooth' })}
    >
      {category.name}
    </Button>
  )
}

/** Yapışkan başlık + kategori çubuğunun alt kenarı (px); bu çizgiyi geçen son bölüm aktiftir. */
const ACTIVE_LINE = 140

/** Kaydırma sırasında hangi kategori bölümünde olunduğunu takip eder. */
function useActiveSection(categories: Category[], enabled: boolean) {
  const [activeId, setActiveId] = useState<number>()
  const ids = categories.map((c) => c.id).join(',')

  useEffect(() => {
    if (!enabled) return
    let frame = 0
    const update = () => {
      frame = 0
      const sections = [...document.querySelectorAll<HTMLElement>('.menu-section')]
      const current = sections.filter((s) => s.getBoundingClientRect().top <= ACTIVE_LINE).at(-1) ?? sections[0]
      if (current) setActiveId(Number(current.dataset.category))
    }
    const onScroll = () => (frame ||= requestAnimationFrame(update))

    update()
    window.addEventListener('scroll', onScroll, { passive: true })
    return () => {
      window.removeEventListener('scroll', onScroll)
      cancelAnimationFrame(frame)
    }
  }, [ids, enabled])

  return activeId ?? categories[0]?.id
}

const sectionId = (categoryId: number) => `category-${categoryId}`

function orderQuantities(order: Order) {
  const quantities = new Map<number, number>()
  for (const item of order.items)
    if (!item.isCancelled && item.productId)
      quantities.set(item.productId, (quantities.get(item.productId) ?? 0) + item.quantity)
  return quantities
}
