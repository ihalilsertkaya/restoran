import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Store } from 'lucide-react'
import { useState } from 'react'
import { toast } from 'sonner'
import { Button } from '@/components/ui/button'
import { Card } from '@/components/ui/card'
import { Input } from '@/components/ui/input'
import { Switch } from '@/components/ui/switch'
import { cn } from '@/lib/utils'
import { api } from '../../api/client'
import { keys, useTrendyolRestaurant } from '../../api/queries'
import type { TrendyolStore, TrendyolWorkingHour } from '../../api/types'
import { useAuth } from '../../auth-context'

const DAYS = [
  ['MONDAY', 'Pazartesi'],
  ['TUESDAY', 'Salı'],
  ['WEDNESDAY', 'Çarşamba'],
  ['THURSDAY', 'Perşembe'],
  ['FRIDAY', 'Cuma'],
  ['SATURDAY', 'Cumartesi'],
  ['SUNDAY', 'Pazar'],
] as const

const TIMES = [15, 20, 25, 30, 35, 40, 45, 50, 55, 60, 65, 70, 75, 80, 85, 90]

/** Restoranı Trendyol'da açıp kapatma, teslimat süresi ve çalışma saatleri. */
export default function TrendyolRestaurant() {
  const store = useTrendyolRestaurant()
  if (store.isPending) return <p className="p-4 text-muted-foreground">Restoran bilgisi yükleniyor…</p>
  if (store.isError) return <p className="p-4 text-destructive">{store.error.message}</p>
  return <StoreForm store={store.data} />
}

function StoreForm({ store }: { store: TrendyolStore }) {
  const queryClient = useQueryClient()
  const { isAdmin } = useAuth()
  const refresh = () => queryClient.invalidateQueries({ queryKey: [...keys.trendyol, 'restaurant'] })
  const open = store.workingStatus === 'OPEN'

  const setStatus = useMutation({
    mutationFn: (value: boolean) => api.put('/trendyol/restaurant/status', { open: value }),
    onSuccess: (_r, value) => {
      toast.success(value ? 'Restoran Trendyol\'da AÇILDI, sipariş alıyorsunuz' : 'Restoran Trendyol\'da KAPATILDI, yeni sipariş gelmez')
      refresh()
    },
  })

  return (
    <div className="mx-auto flex max-w-2xl flex-col gap-4">
      <Card className="gap-4 p-5">
        <div className="flex items-center gap-3">
          <span className="flex size-10 items-center justify-center rounded-full bg-primary/10 text-primary">
            <Store className="size-5" />
          </span>
          <div className="flex-1">
            <h2 className="font-semibold">{store.name}</h2>
            <p className="text-sm text-muted-foreground">{store.deliveryType === 'STORE' ? 'Kendi kuryenizle teslimat' : 'Trendyol kuryesiyle teslimat'}</p>
          </div>
          <span className={cn('rounded-full px-3 py-1 text-sm font-semibold', open ? 'bg-success/15 text-success' : 'bg-destructive/10 text-destructive')}>
            {open ? 'Açık' : 'Kapalı'}
          </span>
        </div>
        <div className="grid grid-cols-2 gap-2">
          <Button className="h-12 text-base" variant={open ? 'default' : 'outline'} disabled={open || setStatus.isPending} onClick={() => setStatus.mutate(true)}>
            Siparişe aç
          </Button>
          <Button className="h-12 text-base" variant={!open ? 'destructive' : 'outline'} disabled={!open || setStatus.isPending} onClick={() => setStatus.mutate(false)}>
            Siparişe kapat
          </Button>
        </div>
        <p className="text-xs text-muted-foreground">Yoğunluk veya mutfak kapanışında yeni sipariş gelmemesi için kullanın. Zaten gelen siparişler etkilenmez.</p>
      </Card>

      {store.deliveryType === 'STORE' && <DeliveryTime initial={store.prepMinutes} onSaved={refresh} />}
      {isAdmin && <WorkingHours initial={store.workingHours} onSaved={refresh} />}
    </div>
  )
}

function DeliveryTime({ initial, onSaved }: { initial: number | null; onSaved: () => void }) {
  const [min, setMin] = useState(initial && initial >= 20 ? initial - 10 : 30)
  const [max, setMax] = useState(initial && initial >= 20 ? initial + 10 : 40)
  const save = useMutation({
    mutationFn: () => api.put('/trendyol/restaurant/delivery-time', { min, max }),
    onSuccess: () => {
      toast.success('Teslimat süresi güncellendi')
      onSaved()
    },
  })
  const select = (value: number, set: (n: number) => void, label: string) => (
    <select className="h-12 flex-1 rounded-lg border bg-background px-3 text-base" value={value} onChange={(e) => set(Number(e.target.value))} aria-label={label}>
      {TIMES.map((t) => (
        <option key={t} value={t}>
          {t} dk
        </option>
      ))}
    </select>
  )

  return (
    <Card className="gap-3 p-5">
      <h2 className="font-semibold">Tahmini teslimat süresi</h2>
      <p className="text-sm text-muted-foreground">Müşteriye gösterilen süre aralığı (kendi kuryenizle teslimat yapıyorsanız).</p>
      <div className="flex items-center gap-2">
        {select(min, setMin, 'En kısa süre')} – {select(max, setMax, 'En uzun süre')}
      </div>
      <Button className="h-12 text-base" onClick={() => save.mutate()} disabled={save.isPending || min >= max}>
        {min >= max ? 'En kısa süre en uzundan küçük olmalı' : 'Kaydet'}
      </Button>
    </Card>
  )
}

/** Gün başına açılış/kapanış; gece yarısını geçen aralık (ör. 11:00-02:30) sunucuda iki kayda bölünür. */
function WorkingHours({ initial, onSaved }: { initial: TrendyolWorkingHour[]; onSaved: () => void }) {
  const [rows, setRows] = useState(() =>
    DAYS.map(([day]) => {
      const first = initial.find((h) => h.dayOfWeek === day && h.openingTime !== '00:00:00') ?? initial.find((h) => h.dayOfWeek === day)
      return { day, on: Boolean(first), open: first?.openingTime.slice(0, 5) ?? '11:00', close: first?.closingTime.slice(0, 5) ?? '23:00' }
    }),
  )
  const save = useMutation({
    mutationFn: () =>
      api.put('/trendyol/restaurant/working-hours', {
        hours: rows.filter((r) => r.on).map((r) => ({ dayOfWeek: r.day, openingTime: r.open, closingTime: r.close })),
      }),
    onSuccess: () => {
      toast.success('Çalışma saatleri güncellendi')
      onSaved()
    },
  })
  const update = (i: number, patch: Partial<(typeof rows)[number]>) => setRows((rs) => rs.map((r, idx) => (idx === i ? { ...r, ...patch } : r)))

  return (
    <Card className="gap-3 p-5">
      <h2 className="font-semibold">Çalışma saatleri</h2>
      <div className="flex flex-col gap-2">
        {rows.map((r, i) => (
          <div key={r.day} className="flex items-center gap-2">
            <Switch checked={r.on} onCheckedChange={(v) => update(i, { on: v })} aria-label={`${DAYS[i][1]} açık`} />
            <span className="w-24 text-sm font-medium">{DAYS[i][1]}</span>
            <Input type="time" className="h-11 w-28 text-base" value={r.open} disabled={!r.on} onChange={(e) => update(i, { open: e.target.value })} />
            <span>–</span>
            <Input type="time" className="h-11 w-28 text-base" value={r.close} disabled={!r.on} onChange={(e) => update(i, { close: e.target.value })} />
          </div>
        ))}
      </div>
      <p className="text-xs text-muted-foreground">Kapanış, açılıştan önceyse ertesi gün sabaha kadar sayılır (ör. 11:00 – 02:30).</p>
      <Button className="h-12 text-base" onClick={() => save.mutate()} disabled={save.isPending}>
        Kaydet
      </Button>
    </Card>
  )
}
