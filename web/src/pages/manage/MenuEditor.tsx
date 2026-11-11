import { ImageIcon, Pencil, Plus } from 'lucide-react'
import { useState } from 'react'
import { Button } from '@/components/ui/button'
import { Skeleton } from '@/components/ui/skeleton'
import { cn } from '@/lib/utils'
import { useMenu } from '../../api/queries'
import type { Category, Product } from '../../api/types'
import { formatMoney } from '../../format'
import { CategoryDialog } from './CategoryDialog'
import { ProductDialog } from './ProductDialog'

type ProductEdit = { product: Product | null; categoryId: number }

/** Kategoriler üstte, seçili kategorinin ürünleri görselli kartlar halinde. Karta dokununca düzenlenir. */
export function MenuEditor() {
  const menu = useMenu()
  const [selectedId, setSelectedId] = useState<number>()
  const [productEdit, setProductEdit] = useState<ProductEdit | null>(null)
  const [categoryEdit, setCategoryEdit] = useState<Category | 'new' | null>(null)

  if (menu.isPending) return <Skeleton className="h-96 rounded-xl" />
  if (menu.isError) return <p className="text-destructive">Menü yüklenemedi.</p>

  const categories = menu.data
  const selected = categories.find((c) => c.id === selectedId) ?? categories[0]

  return (
    <div className="flex flex-col gap-4">
      <div className="no-scrollbar -mx-4 flex gap-2 overflow-x-auto px-4">
        {categories.map((c) => (
          <Button
            key={c.id}
            variant={c.id === selected?.id ? 'default' : 'outline'}
            className="h-11 shrink-0 rounded-full px-4 text-sm"
            onClick={() => setSelectedId(c.id)}
          >
            {c.name}
            <span className="ml-1 rounded-full bg-black/10 px-1.5 text-xs">{c.products.length}</span>
          </Button>
        ))}
        <Button variant="secondary" className="h-11 shrink-0 rounded-full px-4" onClick={() => setCategoryEdit('new')}>
          <Plus /> Kategori
        </Button>
      </div>

      {!selected ? (
        <p className="rounded-xl border bg-card p-8 text-center text-muted-foreground">
          Önce bir kategori ekleyin (ör. Çorbalar, Ana Yemekler, İçecekler).
        </p>
      ) : (
        <>
          <div className="flex items-center justify-between gap-2">
            <h2 className="text-lg font-semibold">{selected.name}</h2>
            <Button variant="ghost" className="h-10" onClick={() => setCategoryEdit(selected)}>
              <Pencil /> Kategoriyi düzenle
            </Button>
          </div>

          <div className="grid grid-cols-2 gap-3 sm:grid-cols-3 lg:grid-cols-4">
            <button
              onClick={() => setProductEdit({ product: null, categoryId: selected.id })}
              className="flex aspect-[4/5] flex-col items-center justify-center gap-2 rounded-xl border-2 border-dashed text-muted-foreground transition hover:border-primary hover:text-primary"
            >
              <Plus className="size-8" />
              <span className="font-medium">Ürün ekle</span>
            </button>
            {selected.products.map((p) => (
              <ProductCard key={p.id} product={p} onClick={() => setProductEdit({ product: p, categoryId: selected.id })} />
            ))}
          </div>
        </>
      )}

      <ProductDialog
        edit={productEdit}
        categories={categories}
        onClose={() => setProductEdit(null)}
        onAddAnother={(categoryId) => setProductEdit({ product: null, categoryId })}
      />
      <CategoryDialog
        category={categoryEdit === 'new' ? null : categoryEdit}
        open={categoryEdit !== null}
        nextSortOrder={categories.length + 1}
        onClose={() => setCategoryEdit(null)}
        onCreated={(id) => setSelectedId(id)}
      />
    </div>
  )
}

function ProductCard({ product, onClick }: { product: Product; onClick: () => void }) {
  return (
    <button
      onClick={onClick}
      className={cn(
        'flex flex-col overflow-hidden rounded-xl border bg-card text-left shadow-xs transition hover:border-primary active:scale-[0.98]',
        !product.isAvailable && 'opacity-60',
      )}
    >
      <div className="relative aspect-square bg-muted">
        {product.imageUrl ? (
          <img src={product.imageUrl} alt="" className="size-full object-cover" loading="lazy" />
        ) : (
          <div className="flex size-full items-center justify-center text-muted-foreground/50">
            <ImageIcon className="size-10" />
          </div>
        )}
        {!product.isAvailable && (
          <span className="absolute top-2 left-2 rounded-full bg-destructive px-2 py-0.5 text-xs font-medium text-white">Tükendi</span>
        )}
      </div>
      <div className="flex flex-col gap-0.5 p-3">
        <span className="truncate font-medium">{product.name}</span>
        <span className="font-semibold text-primary">{formatMoney(product.price)}</span>
      </div>
    </button>
  )
}
