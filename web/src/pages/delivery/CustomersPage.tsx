import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Bike, Plus, Search } from 'lucide-react'
import { useState, type FormEvent } from 'react'
import { useSearchParams } from 'react-router'
import { toast } from 'sonner'
import { ResponsiveDialog } from '@/components/ResponsiveDialog'
import { Button } from '@/components/ui/button'
import { Card } from '@/components/ui/card'
import { Input } from '@/components/ui/input'
import { Skeleton } from '@/components/ui/skeleton'
import { Switch } from '@/components/ui/switch'
import { cn } from '@/lib/utils'
import { api } from '../../api/client'
import { useCouriers } from '../../api/queries'
import type { Courier, Customer } from '../../api/types'
import { formatMoney } from '../../format'
import { CustomerForm } from './CustomerForm'

/** Müşteri defteri ve kurye listesi. */
export default function CustomersPage() {
  const [params, setParams] = useSearchParams()
  const view = params.get('view') === 'couriers' ? 'couriers' : 'customers'
  return (
    <div className="mx-auto flex max-w-3xl flex-col gap-4">
      <div className="flex gap-2">
        {(
          [
            ['customers', 'Müşteriler'],
            ['couriers', 'Kuryeler'],
          ] as const
        ).map(([value, label]) => (
          <Button key={value} variant={view === value ? 'default' : 'secondary'} className="h-10" onClick={() => setParams({ view: value })}>
            {label}
          </Button>
        ))}
      </div>
      {view === 'customers' ? <CustomersView /> : <CouriersView />}
    </div>
  )
}

function CustomersView() {
  const [q, setQ] = useState('')
  const [editing, setEditing] = useState<Customer | 'new' | null>(null)
  const queryClient = useQueryClient()
  const customers = useQuery({
    queryKey: ['customers', 'search', q],
    queryFn: () => api.get<Customer[]>(`/customers?q=${encodeURIComponent(q)}`),
  })

  return (
    <>
      <div className="flex gap-2">
        <div className="relative flex-1">
          <Search className="pointer-events-none absolute top-1/2 left-3 size-4 -translate-y-1/2 text-muted-foreground" />
          <Input className="h-11 pl-9" placeholder="Ad, telefon ya da adres" aria-label="Müşteri ara" value={q} onChange={(e) => setQ(e.target.value)} />
        </div>
        <Button className="h-11" onClick={() => setEditing('new')}>
          <Plus /> Yeni müşteri
        </Button>
      </div>
      {customers.isPending && <Skeleton className="h-40 rounded-xl" />}
      {customers.data?.length === 0 && <p className="rounded-xl border border-dashed p-8 text-center text-muted-foreground">Müşteri bulunamadı.</p>}
      <div className="flex flex-col gap-2">
        {customers.data?.map((c) => (
          <button key={c.id} className="rounded-xl border bg-card p-3 text-left hover:bg-muted/50" onClick={() => setEditing(c)}>
            <div className="flex justify-between gap-2">
              <span className="font-semibold">{c.name}</span>
              <span className="text-muted-foreground tabular-nums">{c.phone}</span>
            </div>
            {c.address && <p className="truncate text-sm text-muted-foreground">{c.address}</p>}
            <p className="text-xs text-muted-foreground">
              {c.orderCount} sipariş · {formatMoney(c.orderTotal)}
              {c.lastOrderAt && ` · son ${new Date(c.lastOrderAt).toLocaleDateString('tr-TR')}`}
            </p>
          </button>
        ))}
      </div>
      <ResponsiveDialog open={editing !== null} onOpenChange={(o) => !o && setEditing(null)} title={editing === 'new' ? 'Yeni müşteri' : 'Müşteriyi düzenle'}>
        {editing !== null && (
          <div className="pb-2">
            <CustomerForm
              customer={editing === 'new' ? null : editing}
              submitLabel="Kaydet"
              onCancel={() => setEditing(null)}
              onSaved={() => {
                setEditing(null)
                toast.success('Müşteri kaydedildi')
                void queryClient.invalidateQueries({ queryKey: ['customers'] })
              }}
            />
          </div>
        )}
      </ResponsiveDialog>
    </>
  )
}

function CouriersView() {
  const couriers = useCouriers()
  const queryClient = useQueryClient()
  const [name, setName] = useState('')
  const [phone, setPhone] = useState('')
  const refresh = () => queryClient.invalidateQueries({ queryKey: ['couriers'] })

  const add = useMutation({
    mutationFn: () => api.post<Courier>('/couriers', { name, phone: phone || null, isActive: true }),
    onSuccess: () => {
      setName('')
      setPhone('')
      void refresh()
    },
  })
  const update = useMutation({
    mutationFn: (c: Courier) => api.put<Courier>(`/couriers/${c.id}`, c),
    onSuccess: () => void refresh(),
  })

  function submit(e: FormEvent) {
    e.preventDefault()
    if (name.trim()) add.mutate()
  }

  return (
    <Card className="gap-3 p-4">
      <p className="text-sm text-muted-foreground">Paket siparişte kurye seçilince sipariş "yolda" sayılır ve fişe kurye adı basılır. İşten ayrılan kuryeyi pasif yapın.</p>
      <form className="flex flex-wrap gap-2" onSubmit={submit}>
        <Input className="h-11 min-w-40 flex-1" placeholder="Kurye adı" aria-label="Kurye adı" maxLength={100} value={name} onChange={(e) => setName(e.target.value)} />
        <Input className="h-11 w-44" type="tel" placeholder="Telefon (isteğe bağlı)" aria-label="Kurye telefonu" value={phone} onChange={(e) => setPhone(e.target.value)} />
        <Button className="h-11" disabled={!name.trim() || add.isPending}>
          <Plus /> Ekle
        </Button>
      </form>
      <ul className="divide-y">
        {couriers.data?.map((c) => (
          <li key={c.id} className={cn('flex items-center gap-3 py-2', !c.isActive && 'text-muted-foreground')}>
            <Bike className="size-4" />
            <span className="flex-1">
              {c.name}
              {c.phone && <span className="ml-2 text-sm text-muted-foreground">{c.phone}</span>}
            </span>
            <span className="text-sm">{c.isActive ? 'Aktif' : 'Pasif'}</span>
            <Switch aria-label={`${c.name} aktif`} checked={c.isActive} onCheckedChange={(isActive) => update.mutate({ ...c, isActive })} />
          </li>
        ))}
      </ul>
    </Card>
  )
}
