import { useMutation, useQueryClient } from '@tanstack/react-query'
import { ChevronLeft, ChevronRight, Phone, Plus, Users } from 'lucide-react'
import { useState, type FormEvent } from 'react'
import { toast } from 'sonner'
import { DialogActions, ResponsiveDialog } from '@/components/ResponsiveDialog'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'
import { Skeleton } from '@/components/ui/skeleton'
import { cn } from '@/lib/utils'
import { api } from '../../api/client'
import { useReservations, useTables } from '../../api/queries'
import type { Reservation, ReservationStatus } from '../../api/types'
import { formatTime, toDateInput } from '../../format'

const STATUS: Record<ReservationStatus, { label: string; variant: 'default' | 'secondary' | 'destructive' | 'outline' }> = {
  Booked: { label: 'Bekleniyor', variant: 'default' },
  Seated: { label: 'Geldi', variant: 'secondary' },
  Cancelled: { label: 'İptal', variant: 'outline' },
  NoShow: { label: 'Gelmedi', variant: 'destructive' },
}

const shiftDate = (date: string, days: number) => {
  const d = new Date(`${date}T12:00:00`)
  d.setDate(d.getDate() + days)
  return toDateInput(d)
}

/** Rezervasyonlar: gün gün liste, ekleme / düzenleme, geldi-gelmedi-iptal. */
export default function ReservationsPage() {
  const [today] = useState(() => toDateInput(new Date()))
  const [date, setDate] = useState(today)
  const [editing, setEditing] = useState<Reservation | 'new' | null>(null)
  const reservations = useReservations(date)
  const queryClient = useQueryClient()
  const setStatus = useMutation({
    mutationFn: ({ id, status }: { id: number; status: ReservationStatus }) => api.post<Reservation>(`/reservations/${id}/status`, { status }),
    onSuccess: () => void queryClient.invalidateQueries({ queryKey: ['reservations'] }),
  })

  const active = (reservations.data ?? []).filter((r) => r.status === 'Booked')
  const people = active.reduce((sum, r) => sum + r.partySize, 0)
  const dayLabel = new Date(`${date}T12:00:00`).toLocaleDateString('tr-TR', { weekday: 'long', day: 'numeric', month: 'long' })

  return (
    <div className="mx-auto flex max-w-3xl flex-col gap-4">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <h1 className="text-xl font-semibold">Rezervasyonlar</h1>
        <Button className="h-10" onClick={() => setEditing('new')}>
          <Plus /> Yeni rezervasyon
        </Button>
      </div>
      <div className="flex flex-wrap items-center gap-2">
        <Button variant="outline" size="icon-lg" aria-label="Önceki gün" onClick={() => setDate(shiftDate(date, -1))}>
          <ChevronLeft />
        </Button>
        <Input type="date" aria-label="Tarih" className="h-10 w-auto" value={date} onChange={(e) => e.target.value && setDate(e.target.value)} />
        <Button variant="outline" size="icon-lg" aria-label="Sonraki gün" onClick={() => setDate(shiftDate(date, 1))}>
          <ChevronRight />
        </Button>
        {date !== today && (
          <Button variant="ghost" className="h-10" onClick={() => setDate(today)}>
            Bugün
          </Button>
        )}
        <span className="ml-auto text-sm text-muted-foreground">
          {dayLabel} · {active.length} rezervasyon, {people} kişi
        </span>
      </div>

      {reservations.isPending && <Skeleton className="h-40 rounded-xl" />}
      {reservations.data?.length === 0 && <p className="rounded-xl border border-dashed p-8 text-center text-muted-foreground">Bu gün için rezervasyon yok.</p>}
      <ul className="flex flex-col gap-2">
        {reservations.data?.map((r) => (
          <li key={r.id} className={cn('flex flex-col gap-2 rounded-xl border bg-card p-3', r.status !== 'Booked' && 'opacity-70')}>
            <div className="flex items-start gap-3">
              <span className="text-2xl font-bold tabular-nums">{formatTime(r.at)}</span>
              <button className="min-w-0 flex-1 text-left" onClick={() => setEditing(r)}>
                <span className="block font-semibold">{r.name}</span>
                <span className="flex flex-wrap items-center gap-x-3 text-sm text-muted-foreground">
                  <span className="flex items-center gap-1">
                    <Users className="size-3.5" /> {r.partySize} kişi
                  </span>
                  {r.tableName && <span>{r.tableName}</span>}
                  {r.phone && (
                    <span className="flex items-center gap-1">
                      <Phone className="size-3.5" /> {r.phone}
                    </span>
                  )}
                </span>
                {r.note && <span className="block text-sm">{r.note}</span>}
              </button>
              <Badge variant={STATUS[r.status].variant}>{STATUS[r.status].label}</Badge>
            </div>
            <div className="flex flex-wrap justify-end gap-2">
              {r.status === 'Booked' ? (
                <>
                  <Button size="sm" variant="ghost" onClick={() => setStatus.mutate({ id: r.id, status: 'Cancelled' })}>
                    İptal
                  </Button>
                  <Button size="sm" variant="outline" onClick={() => setStatus.mutate({ id: r.id, status: 'NoShow' })}>
                    Gelmedi
                  </Button>
                  <Button size="sm" onClick={() => setStatus.mutate({ id: r.id, status: 'Seated' })}>
                    Geldi
                  </Button>
                </>
              ) : (
                <Button size="sm" variant="ghost" onClick={() => setStatus.mutate({ id: r.id, status: 'Booked' })}>
                  Geri al
                </Button>
              )}
            </div>
          </li>
        ))}
      </ul>
      {editing !== null && <ReservationDialog reservation={editing === 'new' ? null : editing} date={date} onClose={() => setEditing(null)} />}
    </div>
  )
}

function ReservationDialog({ reservation, date, onClose }: { reservation: Reservation | null; date: string; onClose: () => void }) {
  const queryClient = useQueryClient()
  const tables = useTables()
  const at = reservation ? new Date(reservation.at) : null
  const [form, setForm] = useState({
    date: at ? toDateInput(at) : date,
    time: at ? formatTime(reservation!.at) : '20:00',
    partySize: String(reservation?.partySize ?? 2),
    name: reservation?.name ?? '',
    phone: reservation?.phone ?? '',
    tableId: reservation?.tableId ? String(reservation.tableId) : '',
    note: reservation?.note ?? '',
  })
  const set = (key: keyof typeof form) => (value: string) => setForm((f) => ({ ...f, [key]: value }))
  const save = useMutation({
    mutationFn: () => {
      const body = {
        date: form.date,
        time: form.time,
        partySize: Number(form.partySize),
        name: form.name,
        phone: form.phone || null,
        tableId: form.tableId ? Number(form.tableId) : null,
        note: form.note || null,
      }
      return reservation ? api.put<Reservation>(`/reservations/${reservation.id}`, body) : api.post<Reservation>('/reservations', body)
    },
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: ['reservations'] })
      toast.success('Rezervasyon kaydedildi')
      onClose()
    },
  })
  function submit(e: FormEvent) {
    e.preventDefault()
    save.mutate()
  }
  const valid = form.name.trim().length >= 2 && Number(form.partySize) >= 1 && !!form.date && !!form.time

  return (
    <ResponsiveDialog open onOpenChange={(o) => !o && onClose()} title={reservation ? 'Rezervasyonu düzenle' : 'Yeni rezervasyon'}>
      <form className="flex flex-col gap-3" onSubmit={submit}>
        <div className="grid grid-cols-3 gap-3">
          <div className="flex flex-col gap-1.5">
            <Label htmlFor="r-date">Tarih</Label>
            <Input id="r-date" type="date" className="h-11" value={form.date} onChange={(e) => set('date')(e.target.value)} />
          </div>
          <div className="flex flex-col gap-1.5">
            <Label htmlFor="r-time">Saat</Label>
            <Input id="r-time" type="time" className="h-11" value={form.time} onChange={(e) => set('time')(e.target.value)} />
          </div>
          <div className="flex flex-col gap-1.5">
            <Label htmlFor="r-size">Kişi</Label>
            <Input id="r-size" type="number" min={1} max={200} className="h-11" value={form.partySize} onChange={(e) => set('partySize')(e.target.value)} />
          </div>
        </div>
        <div className="grid grid-cols-2 gap-3">
          <div className="flex flex-col gap-1.5">
            <Label htmlFor="r-name">Ad soyad</Label>
            <Input id="r-name" className="h-11" maxLength={100} autoFocus={!reservation} value={form.name} onChange={(e) => set('name')(e.target.value)} />
          </div>
          <div className="flex flex-col gap-1.5">
            <Label htmlFor="r-phone">Telefon</Label>
            <Input id="r-phone" type="tel" className="h-11" maxLength={30} value={form.phone} onChange={(e) => set('phone')(e.target.value)} />
          </div>
        </div>
        <div className="flex flex-col gap-1.5">
          <Label htmlFor="r-table">Masa</Label>
          <select id="r-table" className="h-11 rounded-md border bg-background px-2" value={form.tableId} onChange={(e) => set('tableId')(e.target.value)}>
            <option value="">Masa seçilmedi</option>
            {tables.data?.map((t) => (
              <option key={t.id} value={t.id}>
                {t.area ? `${t.area} · ` : ''}
                {t.name}
              </option>
            ))}
          </select>
        </div>
        <div className="flex flex-col gap-1.5">
          <Label htmlFor="r-note">Not</Label>
          <Input id="r-note" className="h-11" maxLength={300} value={form.note} onChange={(e) => set('note')(e.target.value)} placeholder="Ör. doğum günü, bebek sandalyesi" />
        </div>
        <DialogActions>
          <Button type="button" variant="outline" className="h-12" onClick={onClose}>
            Vazgeç
          </Button>
          <Button className="h-12" disabled={!valid || save.isPending}>
            Kaydet
          </Button>
        </DialogActions>
      </form>
    </ResponsiveDialog>
  )
}
