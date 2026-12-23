import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Camera, ImageIcon, Plus, Trash2, X } from 'lucide-react'
import { useEffect, useRef, useState, type DragEvent, type FormEvent } from 'react'
import { toast } from 'sonner'
import { RecipeEditor } from '../stock/RecipeEditor'
import { ConfirmButton } from '@/components/ConfirmButton'
import { ResponsiveDialog } from '@/components/ResponsiveDialog'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'
import { Switch } from '@/components/ui/switch'
import { prepareProductImage } from '@/lib/image'
import { cn } from '@/lib/utils'
import { api } from '../../api/client'
import { keys } from '../../api/queries'
import type { Category, OptionGroup, Product } from '../../api/types'
import { parseAmount } from '../../format'

interface Props {
  /** null iken kapalı. product null ise yeni ürün. */
  edit: { product: Product | null; categoryId: number } | null
  categories: Category[]
  onClose: () => void
  /** "Kaydet ve yenisini ekle": aynı kategoride boş formla devam. */
  onAddAnother: (categoryId: number) => void
}

export function ProductDialog({ edit, categories, onClose, onAddAnother }: Props) {
  // Her yeni ürün formu sıfırdan başlasın diye anahtar değişir.
  const [formKey, setFormKey] = useState(0)
  return (
    <ResponsiveDialog open={edit !== null} onOpenChange={(o) => !o && onClose()} title={edit?.product ? 'Ürünü düzenle' : 'Yeni ürün'}>
      {edit && (
        <ProductForm
          key={`${edit.product?.id ?? 'new'}-${formKey}`}
          product={edit.product}
          initialCategoryId={edit.categoryId}
          categories={categories}
          onClose={onClose}
          onAddAnother={(categoryId) => {
            setFormKey((k) => k + 1)
            onAddAnother(categoryId)
          }}
        />
      )}
    </ResponsiveDialog>
  )
}

function ProductForm({
  product,
  initialCategoryId,
  categories,
  onClose,
  onAddAnother,
}: {
  product: Product | null
  initialCategoryId: number
  categories: Category[]
  onClose: () => void
  onAddAnother: (categoryId: number) => void
}) {
  const queryClient = useQueryClient()
  const [name, setName] = useState(product?.name ?? '')
  const [price, setPrice] = useState(product ? String(product.price).replace('.', ',') : '')
  const [categoryId, setCategoryId] = useState(product?.categoryId ?? initialCategoryId)
  const [isAvailable, setIsAvailable] = useState(product?.isAvailable ?? true)
  const [image, setImage] = useState<ImageChange>({ kind: 'keep' })
  const [groups, setGroups] = useState<GroupDraft[]>(() => (product?.optionGroups ?? []).map(toDraft))
  const nameRef = useRef<HTMLInputElement>(null)

  const save = useMutation({
    mutationFn: async () => {
      const body = {
        name,
        price: parseAmount(price),
        categoryId,
        isAvailable,
        sortOrder: product?.sortOrder ?? 999,
        // Her kayıtta tam liste gönderilir; boş liste tüm seçenekleri siler.
        optionGroups: groups.filter((g) => g.name.trim()).map(toRequest),
      }
      const id = product ? (await api.put(`/products/${product.id}`, body), product.id) : (await api.post<Product>('/products', body)).id

      if (image.kind === 'new') {
        const form = new FormData()
        form.append('file', image.blob, `urun.${image.blob.type.split('/')[1]}`)
        await api.upload(`/products/${id}/image`, form)
      } else if (image.kind === 'remove' && product?.imageUrl) {
        await api.delete(`/products/${id}/image`)
      }
    },
    onSettled: () => queryClient.invalidateQueries({ queryKey: keys.menu }),
  })

  const remove = useMutation({
    mutationFn: () => api.delete(`/products/${product!.id}`),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: keys.menu })
      toast.success('Ürün silindi')
      onClose()
    },
  })

  function submit(addAnother: boolean) {
    return (e?: FormEvent) => {
      e?.preventDefault()
      if (!nameRef.current?.form?.reportValidity()) return
      save.mutate(undefined, {
        onSuccess: () => {
          toast.success(`${name} kaydedildi`)
          if (addAnother) onAddAnother(categoryId)
          else onClose()
        },
      })
    }
  }

  const priceValue = parseAmount(price)

  return (
    <form className="flex flex-col gap-4" onSubmit={submit(false)}>
      <ImagePicker current={product?.imageUrl ?? null} change={image} onChange={setImage} />

      <div className="flex flex-col gap-1.5">
        <Label htmlFor="product-name">Ürün adı</Label>
        <Input
          ref={nameRef}
          id="product-name"
          className="h-12 text-base"
          placeholder="Ör. Adana Kebap"
          value={name}
          onChange={(e) => setName(e.target.value)}
          autoFocus={!product}
          required
        />
      </div>

      <div className="flex flex-col gap-1.5">
        <Label htmlFor="product-price">Fiyat</Label>
        <div className="relative">
          <Input
            id="product-price"
            className="h-14 pr-10 text-2xl font-bold"
            inputMode="decimal"
            placeholder="0"
            value={price}
            onChange={(e) => setPrice(e.target.value)}
            aria-invalid={price !== '' && !(priceValue >= 0)}
            required
          />
          <span className="absolute top-1/2 right-4 -translate-y-1/2 text-xl text-muted-foreground">₺</span>
        </div>
      </div>

      <div className="flex flex-col gap-1.5">
        <Label>Kategori</Label>
        <div className="flex flex-wrap gap-2">
          {categories.map((c) => (
            <Button
              key={c.id}
              type="button"
              variant={c.id === categoryId ? 'default' : 'outline'}
              className="h-10 rounded-full px-4"
              onClick={() => setCategoryId(c.id)}
            >
              {c.name}
            </Button>
          ))}
        </div>
      </div>

      <OptionsEditor groups={groups} onChange={setGroups} />

      {product && <RecipeEditor productId={product.id} />}

      <label className="flex items-center justify-between rounded-xl border px-4 py-3">
        <span>
          <span className="block font-medium">{isAvailable ? 'Satışta' : 'Tükendi'}</span>
          <span className="text-sm text-muted-foreground">Tükendi işaretlenen ürün sipariş ekranında seçilemez.</span>
        </span>
        <Switch checked={isAvailable} onCheckedChange={setIsAvailable} />
      </label>

      <div className="sticky bottom-0 grid grid-cols-2 gap-2 bg-background pt-2 pb-1">
        {product ? (
          <ConfirmButton variant="outline" className="h-12 text-base text-destructive" confirmLabel="Silinsin mi?" onConfirm={() => remove.mutate()}>
            <Trash2 /> Sil
          </ConfirmButton>
        ) : (
          <Button type="button" variant="outline" className="h-12 text-base" onClick={submit(true)} disabled={save.isPending}>
            Kaydet, yenisini ekle
          </Button>
        )}
        <Button className="h-12 text-base" disabled={save.isPending}>
          {save.isPending ? 'Kaydediliyor…' : 'Kaydet'}
        </Button>
      </div>
    </form>
  )
}

/** Form içinde düzenlenen seçenek grubu; fiyat farkı yazı olarak tutulur ("+25", "-60", "12,5"). */
interface GroupDraft {
  name: string
  isRequired: boolean
  allowMultiple: boolean
  options: { name: string; delta: string }[]
}

const toDraft = (g: OptionGroup): GroupDraft => ({
  name: g.name,
  isRequired: g.isRequired,
  allowMultiple: g.allowMultiple,
  options: g.options.map((o) => ({ name: o.name, delta: o.priceDelta === 0 ? '' : String(o.priceDelta).replace('.', ',') })),
})

const toRequest = (g: GroupDraft) => ({
  name: g.name.trim(),
  isRequired: g.isRequired,
  allowMultiple: g.allowMultiple,
  options: g.options.filter((o) => o.name.trim()).map((o) => ({ name: o.name.trim(), priceDelta: parseAmount(o.delta || '0') || 0 })),
})

/** Hazır şablonlar: en sık kullanılan iki grup tek dokunuşla eklenir. */
const PRESETS: { label: string; group: GroupDraft }[] = [
  {
    label: 'Porsiyon',
    group: { name: 'Porsiyon', isRequired: true, allowMultiple: false, options: [{ name: 'Tam', delta: '' }, { name: 'Yarım', delta: '' }] },
  },
  {
    label: 'Ekstra',
    group: { name: 'Ekstra', isRequired: false, allowMultiple: true, options: [{ name: '', delta: '' }] },
  },
]

/**
 * Ürün seçenekleri: gruplar (Porsiyon, Ekstra, Pişirme…) ve içindeki seçenekler.
 * Fiyat farkı ürün fiyatına eklenir; eksi olabilir (yarım porsiyon −60).
 */
function OptionsEditor({ groups, onChange }: { groups: GroupDraft[]; onChange: (groups: GroupDraft[]) => void }) {
  const update = (index: number, patch: Partial<GroupDraft>) => onChange(groups.map((g, i) => (i === index ? { ...g, ...patch } : g)))
  const updateOption = (gi: number, oi: number, patch: Partial<GroupDraft['options'][number]>) =>
    update(gi, { options: groups[gi].options.map((o, i) => (i === oi ? { ...o, ...patch } : o)) })

  return (
    <div className="flex flex-col gap-3 rounded-xl border p-3">
      <div>
        <p className="font-medium">Seçenekler</p>
        <p className="text-sm text-muted-foreground">Porsiyon, ekstra malzeme, pişirme gibi. Garson ürüne dokununca seçer; fiyat farkı fiyata eklenir.</p>
      </div>

      {groups.map((group, gi) => (
        <div key={gi} className="flex flex-col gap-3 rounded-lg bg-muted/50 p-3">
          <div className="flex items-center gap-2">
            <Input
              className="h-11 flex-1 bg-background text-base font-medium"
              placeholder="Grup adı (ör. Porsiyon)"
              value={group.name}
              onChange={(e) => update(gi, { name: e.target.value })}
              aria-label="Grup adı"
            />
            <Button type="button" variant="ghost" size="icon-lg" onClick={() => onChange(groups.filter((_, i) => i !== gi))} aria-label="Grubu sil">
              <Trash2 className="text-destructive" />
            </Button>
          </div>

          <div className="grid gap-2 sm:grid-cols-2">
            <label className="flex items-center justify-between gap-2 rounded-lg bg-background px-3 py-2 text-sm">
              Zorunlu
              <Switch checked={group.isRequired} onCheckedChange={(v) => update(gi, { isRequired: v })} />
            </label>
            <label className="flex items-center justify-between gap-2 rounded-lg bg-background px-3 py-2 text-sm">
              Birden fazla seçilebilir
              <Switch checked={group.allowMultiple} onCheckedChange={(v) => update(gi, { allowMultiple: v })} />
            </label>
          </div>

          <div className="flex flex-col gap-2">
            {group.options.map((option, oi) => (
              <div key={oi} className="flex items-center gap-2">
                <Input
                  className="h-11 flex-1 bg-background text-base"
                  placeholder="Seçenek (ör. Yarım)"
                  value={option.name}
                  onChange={(e) => updateOption(gi, oi, { name: e.target.value })}
                  aria-label="Seçenek adı"
                />
                <div className="relative w-28 shrink-0">
                  <Input
                    className="h-11 bg-background pr-7 text-base"
                    inputMode="decimal"
                    placeholder="± fiyat"
                    value={option.delta}
                    onChange={(e) => updateOption(gi, oi, { delta: e.target.value })}
                    aria-label="Fiyat farkı"
                  />
                  <span className="absolute top-1/2 right-3 -translate-y-1/2 text-sm text-muted-foreground">₺</span>
                </div>
                <Button
                  type="button"
                  variant="ghost"
                  size="icon-lg"
                  onClick={() => update(gi, { options: group.options.filter((_, i) => i !== oi) })}
                  aria-label="Seçeneği sil"
                >
                  <X />
                </Button>
              </div>
            ))}
            <Button
              type="button"
              variant="ghost"
              className="h-10 justify-start self-start px-2"
              onClick={() => update(gi, { options: [...group.options, { name: '', delta: '' }] })}
            >
              <Plus /> Seçenek ekle
            </Button>
          </div>
        </div>
      ))}

      <div className="flex flex-wrap gap-2">
        {PRESETS.map((preset) => (
          <Button
            key={preset.label}
            type="button"
            variant="outline"
            className="h-10 rounded-full px-4"
            onClick={() => onChange([...groups, structuredClone(preset.group)])}
          >
            <Plus /> {preset.label}
          </Button>
        ))}
        <Button
          type="button"
          variant="outline"
          className="h-10 rounded-full px-4"
          onClick={() => onChange([...groups, { name: '', isRequired: false, allowMultiple: false, options: [{ name: '', delta: '' }] }])}
        >
          <Plus /> Başka grup
        </Button>
      </div>
    </div>
  )
}

type ImageChange = { kind: 'keep' } | { kind: 'remove' } | { kind: 'new'; blob: Blob; previewUrl: string }

/** Kamera / galeri / sürükle-bırak ile görsel seçimi; önizleme hemen görünür. */
function ImagePicker({ current, change, onChange }: { current: string | null; change: ImageChange; onChange: (c: ImageChange) => void }) {
  const inputRef = useRef<HTMLInputElement>(null)
  const [busy, setBusy] = useState(false)
  const [dragging, setDragging] = useState(false)

  const preview = change.kind === 'new' ? change.previewUrl : change.kind === 'remove' ? null : current

  // Önizleme için oluşturulan geçici adres işi bitince bırakılır.
  useEffect(() => () => {
    if (change.kind === 'new') URL.revokeObjectURL(change.previewUrl)
  }, [change])

  async function pick(file: File | undefined) {
    if (!file) return
    setBusy(true)
    try {
      const blob = await prepareProductImage(file)
      onChange({ kind: 'new', blob, previewUrl: URL.createObjectURL(blob) })
    } catch (e) {
      toast.error(e instanceof Error ? e.message : 'Görsel okunamadı.')
    } finally {
      setBusy(false)
    }
  }

  function onDrop(e: DragEvent) {
    e.preventDefault()
    setDragging(false)
    pick(e.dataTransfer.files[0])
  }

  return (
    <div className="flex items-center gap-4">
      <button
        type="button"
        onClick={() => inputRef.current?.click()}
        onDragOver={(e) => {
          e.preventDefault()
          setDragging(true)
        }}
        onDragLeave={() => setDragging(false)}
        onDrop={onDrop}
        className={cn(
          'relative flex size-28 shrink-0 items-center justify-center overflow-hidden rounded-xl border-2 border-dashed bg-muted text-muted-foreground transition hover:border-primary sm:size-32',
          dragging && 'border-primary bg-primary/5',
          preview && 'border-solid',
        )}
        aria-label="Görsel seç"
      >
        {preview ? <img src={preview} alt="" className="size-full object-cover" /> : <ImageIcon className="size-10" />}
        {busy && <span className="absolute inset-0 flex items-center justify-center bg-background/70 text-sm">İşleniyor…</span>}
      </button>

      <div className="flex flex-col gap-2">
        <Button type="button" variant="secondary" className="h-11 justify-start" onClick={() => inputRef.current?.click()} disabled={busy}>
          <Camera /> {preview ? 'Görseli değiştir' : 'Fotoğraf çek veya seç'}
        </Button>
        {preview && (
          <Button type="button" variant="ghost" className="h-10 justify-start text-destructive" onClick={() => onChange({ kind: 'remove' })}>
            <X /> Görseli kaldır
          </Button>
        )}
        <p className="text-xs text-muted-foreground">Kare olarak kırpılır. Bilgisayarda sürükleyip bırakabilirsiniz.</p>
      </div>

      {/* accept=image/* telefonda/tablette kamera ve galeri seçeneklerini birlikte sunar. */}
      <input ref={inputRef} type="file" accept="image/*" className="hidden" onChange={(e) => pick(e.target.files?.[0])} />
    </div>
  )
}
