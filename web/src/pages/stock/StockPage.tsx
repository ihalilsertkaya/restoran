import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { AlertTriangle, Plus } from 'lucide-react'
import { useState, type FormEvent } from 'react'
import { toast } from 'sonner'
import { DialogActions, ResponsiveDialog } from '@/components/ResponsiveDialog'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'
import { Skeleton } from '@/components/ui/skeleton'
import { Switch } from '@/components/ui/switch'
import { cn } from '@/lib/utils'
import { api } from '../../api/client'
import { useStock } from '../../api/queries'
import type { StockItem, StockMovement, StockMovementKind } from '../../api/types'
import { useAuth } from '../../auth-context'
import { formatDateTime, parseAmount } from '../../format'
import { formatQty, MOVEMENT_LABELS, UNITS } from './stockLabels'

type Dialog = { kind: 'edit'; item: StockItem | null } | { kind: 'move'; item: StockItem; movement: Exclude<StockMovementKind, 'Sale'> } | { kind: 'history'; item: StockItem }

/** Stok: malzemeler, mal girişi, fire, sayım. Satışlar reçeteye göre otomatik düşer. */
export default function StockPage() {
  const stock = useStock()
  const { isAdmin } = useAuth()
  const [dialog, setDialog] = useState<Dialog | null>(null)
  const [showPassive, setShowPassive] = useState(false)
  const close = () => setDialog(null)

  if (stock.isPending) return <Skeleton className="mx-auto h-64 max-w-4xl rounded-xl" />
  if (stock.isError) return <p className="text-destructive">Stok yüklenemedi: {stock.error.message}</p>

  const low = stock.data.filter((s) => s.isLow)
  const visible = stock.data.filter((s) => showPassive || s.isActive)

  return (
    <div className="mx-auto flex max-w-4xl flex-col gap-4">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <h1 className="text-xl font-semibold">Stok</h1>
        {isAdmin && (
          <Button className="h-10" onClick={() => setDialog({ kind: 'edit', item: null })}>
            <Plus /> Malzeme ekle
          </Button>
        )}
      </div>
      {low.length > 0 && (
        <p className="flex items-start gap-2 rounded-xl border border-destructive/40 bg-destructive/5 p-3 text-sm">
          <AlertTriangle className="mt-0.5 size-4 shrink-0 text-destructive" />
          <span>
            <b>Azalan stok:</b> {low.map((s) => `${s.name} (${formatQty(s.quantity, s.unit)})`).join(', ')}
          </span>
        </p>
      )}
      {stock.data.length === 0 ? (
        <p className="rounded-xl border border-dashed p-8 text-center text-muted-foreground">
          Henüz malzeme yok. {isAdmin ? 'Malzeme ekleyip ürünlere reçete tanımlayın (Menü → ürün → Reçete).' : 'Yönetici malzeme eklemeli.'}
        </p>
      ) : (
        <div className="overflow-hidden rounded-xl border bg-card">
          <table className="w-full text-sm">
            <thead className="bg-muted/50 text-left text-muted-foreground">
              <tr>
                <th className="px-3 py-2 font-medium">Malzeme</th>
                <th className="px-3 py-2 text-right font-medium">Mevcut</th>
                <th className="hidden px-3 py-2 text-right font-medium sm:table-cell">Kritik</th>
                <th className="px-3 py-2" />
              </tr>
            </thead>
            <tbody className="divide-y">
              {visible.map((s) => (
                <tr key={s.id} className={cn(!s.isActive && 'text-muted-foreground')}>
                  <td className="px-3 py-2">
                    <button className="text-left font-medium hover:underline" onClick={() => setDialog({ kind: 'history', item: s })}>
                      {s.name}
                    </button>
                    <span className="block text-xs text-muted-foreground">
                      {s.productCount > 0 ? `${s.productCount} üründe kullanılıyor` : 'Reçetede yok'}
                      {!s.isActive && ' · pasif'}
                    </span>
                  </td>
                  <td className={cn('px-3 py-2 text-right font-semibold tabular-nums', s.isLow && 'text-destructive', s.quantity < 0 && 'text-destructive')}>
                    {formatQty(s.quantity, s.unit)}
                    {s.isLow && (
                      <Badge variant="destructive" className="ml-2">
                        az
                      </Badge>
                    )}
                  </td>
                  <td className="hidden px-3 py-2 text-right text-muted-foreground tabular-nums sm:table-cell">{s.minQuantity > 0 ? formatQty(s.minQuantity) : '—'}</td>
                  <td className="px-3 py-2">
                    <div className="flex justify-end gap-1">
                      <Button size="sm" onClick={() => setDialog({ kind: 'move', item: s, movement: 'Purchase' })}>
                        Giriş
                      </Button>
                      <Button size="sm" variant="outline" onClick={() => setDialog({ kind: 'move', item: s, movement: 'Waste' })}>
                        Fire
                      </Button>
                      <Button size="sm" variant="outline" onClick={() => setDialog({ kind: 'move', item: s, movement: 'Count' })}>
                        Sayım
                      </Button>
                      {isAdmin && (
                        <Button size="sm" variant="ghost" onClick={() => setDialog({ kind: 'edit', item: s })}>
                          Düzenle
                        </Button>
                      )}
                    </div>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
      {stock.data.some((s) => !s.isActive) && (
        <label className="flex items-center gap-2 self-start text-sm text-muted-foreground">
          <Switch checked={showPassive} onCheckedChange={setShowPassive} /> Pasif malzemeleri göster
        </label>
      )}

      {dialog?.kind === 'edit' && <EditDialog item={dialog.item} onClose={close} />}
      {dialog?.kind === 'move' && <MovementDialog item={dialog.item} kind={dialog.movement} onClose={close} />}
      {dialog?.kind === 'history' && <HistoryDialog item={dialog.item} onClose={close} />}
    </div>
  )
}

function EditDialog({ item, onClose }: { item: StockItem | null; onClose: () => void }) {
  const queryClient = useQueryClient()
  const [name, setName] = useState(item?.name ?? '')
  const [unit, setUnit] = useState(item?.unit ?? 'adet')
  const [min, setMin] = useState(item ? String(item.minQuantity).replace('.', ',') : '')
  const [isActive, setIsActive] = useState(item?.isActive ?? true)
  const save = useMutation({
    mutationFn: () => {
      const body = { name, unit, minQuantity: min ? parseAmount(min) : 0, isActive }
      return item ? api.put<StockItem>(`/stock/${item.id}`, body) : api.post<StockItem>('/stock', body)
    },
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: ['stock'] })
      toast.success('Malzeme kaydedildi')
      onClose()
    },
  })
  function submit(e: FormEvent) {
    e.preventDefault()
    if (name.trim()) save.mutate()
  }
  return (
    <ResponsiveDialog open onOpenChange={(o) => !o && onClose()} title={item ? item.name : 'Yeni malzeme'}>
      <form className="flex flex-col gap-3" onSubmit={submit}>
        <div className="flex flex-col gap-1.5">
          <Label htmlFor="stock-name">Ad</Label>
          <Input id="stock-name" className="h-11" maxLength={100} autoFocus value={name} onChange={(e) => setName(e.target.value)} placeholder="Ör. Kıyma, Lavaş, Kola 330 ml" />
        </div>
        <div className="flex flex-col gap-1.5">
          <Label>Birim</Label>
          <div className="flex flex-wrap gap-2">
            {UNITS.map((u) => (
              <Button key={u} type="button" variant={unit === u ? 'default' : 'outline'} className="h-10 rounded-full px-4" onClick={() => setUnit(u)}>
                {u}
              </Button>
            ))}
          </div>
        </div>
        <div className="flex flex-col gap-1.5">
          <Label htmlFor="stock-min">Kritik seviye ({unit})</Label>
          <Input id="stock-min" className="h-11" inputMode="decimal" value={min} onChange={(e) => setMin(e.target.value)} placeholder="Bunun altına inince uyarı verilir" />
        </div>
        {item && (
          <label className="flex items-center justify-between rounded-xl border px-4 py-3">
            <span>{isActive ? 'Aktif' : 'Pasif (kullanılmıyor)'}</span>
            <Switch checked={isActive} onCheckedChange={setIsActive} />
          </label>
        )}
        <DialogActions>
          <Button type="button" variant="outline" className="h-12" onClick={onClose}>
            Vazgeç
          </Button>
          <Button className="h-12" disabled={!name.trim() || save.isPending}>
            Kaydet
          </Button>
        </DialogActions>
      </form>
    </ResponsiveDialog>
  )
}

const MOVE_TEXT: Record<Exclude<StockMovementKind, 'Sale'>, { title: string; label: string; hint: string }> = {
  Purchase: { title: 'Mal girişi', label: 'Gelen miktar', hint: 'Depoya giren miktar mevcut stoğa eklenir.' },
  Waste: { title: 'Fire', label: 'Fire miktarı', hint: 'Bozulan, dökülen ya da atılan miktar stoktan düşülür.' },
  Count: { title: 'Sayım', label: 'Sayılan miktar', hint: 'Depoda saydığınız gerçek miktarı girin; fark kaydedilir.' },
}

function MovementDialog({ item, kind, onClose }: { item: StockItem; kind: Exclude<StockMovementKind, 'Sale'>; onClose: () => void }) {
  const queryClient = useQueryClient()
  const [quantity, setQuantity] = useState('')
  const [note, setNote] = useState('')
  const text = MOVE_TEXT[kind]
  const value = parseAmount(quantity)
  const valid = kind === 'Count' ? value >= 0 : value > 0
  const save = useMutation({
    mutationFn: () => api.post<StockItem>(`/stock/${item.id}/movements`, { kind, quantity: value, note: note || null }),
    onSuccess: (saved) => {
      void queryClient.invalidateQueries({ queryKey: ['stock'] })
      toast.success(`${item.name}: ${formatQty(saved.quantity, saved.unit)}`)
      onClose()
    },
  })
  function submit(e: FormEvent) {
    e.preventDefault()
    if (quantity !== '' && valid) save.mutate()
  }
  return (
    <ResponsiveDialog open onOpenChange={(o) => !o && onClose()} title={`${text.title} · ${item.name}`} description={`Mevcut: ${formatQty(item.quantity, item.unit)}`}>
      <form className="flex flex-col gap-3" onSubmit={submit}>
        <div className="flex flex-col gap-1.5">
          <Label htmlFor="move-qty">
            {text.label} ({item.unit})
          </Label>
          <Input id="move-qty" className="h-12 text-lg" inputMode="decimal" autoFocus value={quantity} onChange={(e) => setQuantity(e.target.value)} />
          <p className="text-xs text-muted-foreground">
            {text.hint}
            {kind === 'Count' && quantity !== '' && valid && ` Fark: ${formatQty(value - item.quantity, item.unit)}`}
          </p>
        </div>
        <div className="flex flex-col gap-1.5">
          <Label htmlFor="move-note">Not</Label>
          <Input id="move-note" className="h-11" maxLength={200} value={note} onChange={(e) => setNote(e.target.value)} placeholder={kind === 'Purchase' ? 'Ör. Kasap Ahmet, fatura no' : ''} />
        </div>
        <DialogActions>
          <Button type="button" variant="outline" className="h-12" onClick={onClose}>
            Vazgeç
          </Button>
          <Button className="h-12" disabled={quantity === '' || !valid || save.isPending}>
            Kaydet
          </Button>
        </DialogActions>
      </form>
    </ResponsiveDialog>
  )
}

function HistoryDialog({ item, onClose }: { item: StockItem; onClose: () => void }) {
  const movements = useQuery({ queryKey: ['stock', item.id, 'movements'], queryFn: () => api.get<StockMovement[]>(`/stock/${item.id}/movements`) })
  return (
    <ResponsiveDialog open onOpenChange={(o) => !o && onClose()} title={item.name} description={`Mevcut: ${formatQty(item.quantity, item.unit)} · son 100 hareket`}>
      <div className="max-h-[60vh] overflow-y-auto pb-2">
        {movements.isPending && <Skeleton className="h-32" />}
        {movements.data?.length === 0 && <p className="py-6 text-center text-muted-foreground">Hareket yok.</p>}
        <ul className="divide-y text-sm">
          {movements.data?.map((m) => (
            <li key={m.id} className="flex items-center justify-between gap-2 py-2">
              <span className="min-w-0">
                <span className="font-medium">{MOVEMENT_LABELS[m.kind]}</span>
                {m.orderId && <span className="text-muted-foreground"> · adisyon #{m.orderId}</span>}
                {m.note && <span className="text-muted-foreground"> · {m.note}</span>}
                <span className="block text-xs text-muted-foreground">
                  {formatDateTime(m.at)}
                  {m.user && ` · ${m.user}`}
                </span>
              </span>
              <span className={cn('shrink-0 font-semibold tabular-nums', m.quantity < 0 ? 'text-destructive' : 'text-success')}>
                {m.quantity > 0 && '+'}
                {formatQty(m.quantity, item.unit)}
              </span>
            </li>
          ))}
        </ul>
      </div>
    </ResponsiveDialog>
  )
}
