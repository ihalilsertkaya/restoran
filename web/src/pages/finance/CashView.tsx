import { useMutation, useQueryClient } from '@tanstack/react-query'
import { ArrowDownToLine, ArrowUpFromLine, Lock, LockOpen } from 'lucide-react'
import { useState, type FormEvent } from 'react'
import { toast } from 'sonner'
import { DialogActions, ResponsiveDialog } from '@/components/ResponsiveDialog'
import { Button } from '@/components/ui/button'
import { Card } from '@/components/ui/card'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'
import { Skeleton } from '@/components/ui/skeleton'
import { cn } from '@/lib/utils'
import { api } from '../../api/client'
import { keys, useCashSessions, useCurrentCash } from '../../api/queries'
import type { CashMovementKind, CashSession } from '../../api/types'
import { formatMoney, parseAmount } from '../../format'

const dateTime = (iso: string) => new Date(iso).toLocaleString('tr-TR', { dateStyle: 'short', timeStyle: 'short' })

function useCashMutation<T>(fn: (body: T) => Promise<CashSession>, success: string, onDone?: () => void) {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: fn,
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: keys.cash })
      toast.success(success)
      onDone?.()
    },
  })
}

/** Kasa: açılış, gün içi para giriş/çıkışı, sayımla kapanış ve geçmiş kasalar. */
export default function CashView() {
  const current = useCurrentCash()
  const [dialog, setDialog] = useState<'close' | CashMovementKind | null>(null)

  if (current.isPending) return <Skeleton className="h-64 rounded-xl" />
  if (current.isError) return <p className="text-destructive">Kasa bilgisi alınamadı: {current.error.message}</p>

  const session = current.data.session
  return (
    <div className="flex flex-col gap-4">
      {session ? (
        <OpenSession session={session} onAction={setDialog} />
      ) : (
        <OpenForm suggested={current.data.lastCountedCash} />
      )}
      {session && dialog === 'close' && <CloseDialog session={session} onClose={() => setDialog(null)} />}
      {session && (dialog === 'In' || dialog === 'Out') && <MovementDialog kind={dialog} onClose={() => setDialog(null)} />}
      <History />
    </div>
  )
}

function OpenForm({ suggested }: { suggested: number | null }) {
  const [amount, setAmount] = useState(suggested != null ? String(suggested) : '')
  const [note, setNote] = useState('')
  const open = useCashMutation(
    () => api.post<CashSession>('/cash/open', { openingCash: parseAmount(amount || '0'), note: note || null }),
    'Kasa açıldı',
  )
  const value = parseAmount(amount || '0')

  function submit(e: FormEvent) {
    e.preventDefault()
    open.mutate(undefined)
  }

  return (
    <Card className="gap-4 p-5">
      <div className="flex items-center gap-2">
        <Lock className="size-5 text-muted-foreground" />
        <div>
          <h2 className="font-semibold">Kasa kapalı</h2>
          <p className="text-sm text-muted-foreground">Güne başlarken kasadaki parayı sayıp girin. Akşam kapanışta fark buna göre hesaplanır.</p>
        </div>
      </div>
      <form className="flex flex-col gap-3 sm:flex-row sm:items-end" onSubmit={submit}>
        <div className="flex flex-1 flex-col gap-1.5">
          <Label htmlFor="opening-cash">Başlangıç parası (₺)</Label>
          <Input id="opening-cash" inputMode="decimal" className="h-11 text-base" value={amount} onChange={(e) => setAmount(e.target.value)} placeholder="0" />
        </div>
        <div className="flex flex-1 flex-col gap-1.5">
          <Label htmlFor="opening-note">Not (isteğe bağlı)</Label>
          <Input id="opening-note" className="h-11" maxLength={300} value={note} onChange={(e) => setNote(e.target.value)} />
        </div>
        <Button className="h-11" disabled={open.isPending || Number.isNaN(value) || value < 0}>
          <LockOpen /> Kasayı aç
        </Button>
      </form>
      {suggested != null && <p className="text-xs text-muted-foreground">Önceki kapanışta sayılan: {formatMoney(suggested)}</p>}
    </Card>
  )
}

function BreakdownRows({ session }: { session: CashSession }) {
  const b = session.breakdown
  const rows: [string, number, '+' | '−' | ''][] = [
    ['Başlangıç parası', b.openingCash, ''],
    ['Nakit satış', b.cashSales, '+'],
    ['Veresiye tahsilatı (nakit)', b.customerCollections, '+'],
    ['Tedarikçiye nakit ödeme', b.supplierPayments, '−'],
    ['Nakit giderler', b.expenses, '−'],
    ['Para girişi', b.movementsIn, '+'],
    ['Para çıkışı', b.movementsOut, '−'],
  ]
  return (
    <dl className="flex flex-col gap-1.5 text-sm">
      {rows
        .filter(([, value, sign]) => sign === '' || value !== 0)
        .map(([label, value, sign]) => (
          <div key={label} className="flex justify-between gap-2">
            <dt className="text-muted-foreground">
              {sign && <span className="inline-block w-4">{sign}</span>}
              {label}
            </dt>
            <dd className="tabular-nums">{formatMoney(value)}</dd>
          </div>
        ))}
      <div className="flex justify-between gap-2 border-t pt-2 text-base font-semibold">
        <dt>Kasada olması gereken</dt>
        <dd className="tabular-nums">{formatMoney(b.expectedCash)}</dd>
      </div>
    </dl>
  )
}

function OpenSession({ session, onAction }: { session: CashSession; onAction: (a: 'close' | CashMovementKind) => void }) {
  return (
    <Card className="gap-4 p-5">
      <div className="flex flex-wrap items-start justify-between gap-2">
        <div className="flex items-center gap-2">
          <LockOpen className="size-5 text-emerald-600" />
          <div>
            <h2 className="font-semibold">Kasa açık</h2>
            <p className="text-sm text-muted-foreground">
              {dateTime(session.openedAt)}
              {session.openedBy && ` · ${session.openedBy}`}
            </p>
          </div>
        </div>
        <span className="text-2xl font-semibold tabular-nums">{formatMoney(session.breakdown.expectedCash)}</span>
      </div>
      <BreakdownRows session={session} />
      {session.movements.length > 0 && (
        <div className="flex flex-col gap-1 border-t pt-3 text-sm">
          <p className="font-medium">Para giriş / çıkışları</p>
          {session.movements.map((m) => (
            <div key={m.id} className="flex justify-between gap-2">
              <span className="text-muted-foreground">
                {new Date(m.at).toLocaleTimeString('tr-TR', { hour: '2-digit', minute: '2-digit' })} · {m.reason}
                {m.user && ` · ${m.user}`}
              </span>
              <span className={cn('tabular-nums', m.kind === 'Out' && 'text-destructive')}>
                {m.kind === 'Out' ? '−' : '+'}
                {formatMoney(m.amount)}
              </span>
            </div>
          ))}
        </div>
      )}
      <div className="grid grid-cols-3 gap-2">
        <Button variant="outline" className="h-11" onClick={() => onAction('In')}>
          <ArrowDownToLine /> Para ekle
        </Button>
        <Button variant="outline" className="h-11" onClick={() => onAction('Out')}>
          <ArrowUpFromLine /> Para çıkar
        </Button>
        <Button className="h-11" onClick={() => onAction('close')}>
          <Lock /> Kasayı kapat
        </Button>
      </div>
    </Card>
  )
}

function MovementDialog({ kind, onClose }: { kind: CashMovementKind; onClose: () => void }) {
  const [amount, setAmount] = useState('')
  const [reason, setReason] = useState('')
  const save = useCashMutation(
    () => api.post<CashSession>('/cash/movements', { kind, amount: parseAmount(amount), reason: reason.trim() }),
    kind === 'In' ? 'Para girişi kaydedildi' : 'Para çıkışı kaydedildi',
    onClose,
  )
  const value = parseAmount(amount)

  function submit(e: FormEvent) {
    e.preventDefault()
    save.mutate(undefined)
  }

  return (
    <ResponsiveDialog
      open
      onOpenChange={(open) => !open && onClose()}
      title={kind === 'In' ? 'Kasaya para ekle' : 'Kasadan para çıkar'}
      description={kind === 'In' ? 'Ör. bozuk para eklendi.' : 'Ör. bankaya yatırıldı, patron aldı. Gider için Giderler bölümünü kullanın.'}
    >
      <form className="flex flex-col gap-4" onSubmit={submit}>
        <div className="flex flex-col gap-1.5">
          <Label htmlFor="movement-amount">Tutar (₺)</Label>
          <Input id="movement-amount" inputMode="decimal" className="h-11 text-base" value={amount} onChange={(e) => setAmount(e.target.value)} autoFocus />
        </div>
        <div className="flex flex-col gap-1.5">
          <Label htmlFor="movement-reason">Açıklama</Label>
          <Input id="movement-reason" className="h-11" maxLength={200} value={reason} onChange={(e) => setReason(e.target.value)} />
        </div>
        <DialogActions>
          <Button type="button" variant="outline" className="h-12" onClick={onClose}>
            Vazgeç
          </Button>
          <Button className="h-12" disabled={!(value > 0) || reason.trim().length < 2 || save.isPending}>
            Kaydet
          </Button>
        </DialogActions>
      </form>
    </ResponsiveDialog>
  )
}

function DifferenceText({ difference }: { difference: number }) {
  if (Math.abs(difference) < 0.005) return <span className="text-emerald-700 dark:text-emerald-400">Tam</span>
  return difference > 0 ? (
    <span className="text-amber-700 dark:text-amber-400">{formatMoney(difference)} fazla</span>
  ) : (
    <span className="text-destructive">{formatMoney(-difference)} eksik</span>
  )
}

function CloseDialog({ session, onClose }: { session: CashSession; onClose: () => void }) {
  const [counted, setCounted] = useState('')
  const [note, setNote] = useState('')
  const value = parseAmount(counted)
  const valid = counted.trim() !== '' && !Number.isNaN(value) && value >= 0
  const close = useCashMutation(
    () => api.post<CashSession>('/cash/close', { countedCash: value, note: note || null }),
    'Kasa kapatıldı',
    onClose,
  )

  function submit(e: FormEvent) {
    e.preventDefault()
    close.mutate(undefined)
  }

  return (
    <ResponsiveDialog open onOpenChange={(open) => !open && onClose()} title="Kasayı kapat" description="Kasadaki nakdi sayıp girin.">
      <form className="flex flex-col gap-4" onSubmit={submit}>
        <BreakdownRows session={session} />
        <div className="flex flex-col gap-1.5">
          <Label htmlFor="counted-cash">Sayılan nakit (₺)</Label>
          <Input id="counted-cash" inputMode="decimal" className="h-12 text-lg" value={counted} onChange={(e) => setCounted(e.target.value)} autoFocus />
          {valid && (
            <p className="text-sm font-medium">
              Fark: <DifferenceText difference={value - session.breakdown.expectedCash} />
            </p>
          )}
        </div>
        <div className="flex flex-col gap-1.5">
          <Label htmlFor="closing-note">Not (fark varsa sebebi)</Label>
          <Input id="closing-note" className="h-11" maxLength={300} value={note} onChange={(e) => setNote(e.target.value)} />
        </div>
        <DialogActions>
          <Button type="button" variant="outline" className="h-12" onClick={onClose}>
            Vazgeç
          </Button>
          <Button className="h-12" disabled={!valid || close.isPending}>
            Kapat
          </Button>
        </DialogActions>
      </form>
    </ResponsiveDialog>
  )
}

function History() {
  const sessions = useCashSessions()
  const closed = (sessions.data ?? []).filter((s) => s.closedAt)
  const [selected, setSelected] = useState<CashSession | null>(null)
  if (closed.length === 0) return null
  return (
    <div className="flex flex-col gap-2">
      <h2 className="font-semibold">Geçmiş kasalar</h2>
      <Card className="gap-0 divide-y overflow-hidden py-0">
        {closed.map((s) => (
          <button key={s.id} type="button" className="flex items-center gap-3 px-4 py-3 text-left hover:bg-muted/50" onClick={() => setSelected(s)}>
            <span className="min-w-0 flex-1">
              <span className="block font-medium">{new Date(s.openedAt).toLocaleDateString('tr-TR', { weekday: 'short', day: 'numeric', month: 'long' })}</span>
              <span className="block text-sm text-muted-foreground">
                Olması gereken {formatMoney(s.breakdown.expectedCash)} · sayılan {formatMoney(s.countedCash ?? 0)}
              </span>
            </span>
            <span className="shrink-0 text-sm font-medium">
              <DifferenceText difference={s.difference ?? 0} />
            </span>
          </button>
        ))}
      </Card>
      {selected && (
        <ResponsiveDialog
          open
          onOpenChange={(open) => !open && setSelected(null)}
          title={`Kasa · ${new Date(selected.openedAt).toLocaleDateString('tr-TR', { dateStyle: 'long' })}`}
          description={`${dateTime(selected.openedAt)} – ${dateTime(selected.closedAt!)}`}
        >
          <div className="flex flex-col gap-3 pb-2 text-sm">
            <BreakdownRows session={selected} />
            <div className="flex justify-between gap-2">
              <span className="text-muted-foreground">Sayılan</span>
              <span className="font-medium tabular-nums">{formatMoney(selected.countedCash ?? 0)}</span>
            </div>
            <div className="flex justify-between gap-2">
              <span className="text-muted-foreground">Fark</span>
              <span className="font-medium">
                <DifferenceText difference={selected.difference ?? 0} />
              </span>
            </div>
            <p className="text-muted-foreground">
              Açan: {selected.openedBy ?? '–'} · Kapatan: {selected.closedBy ?? '–'}
            </p>
            {selected.openingNote && <p>Açılış notu: {selected.openingNote}</p>}
            {selected.closingNote && <p>Kapanış notu: {selected.closingNote}</p>}
          </div>
        </ResponsiveDialog>
      )}
    </div>
  )
}
