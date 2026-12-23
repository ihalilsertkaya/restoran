import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Plus } from 'lucide-react'
import { useState, type FormEvent } from 'react'
import { toast } from 'sonner'
import { ConfirmButton } from '@/components/ConfirmButton'
import { DialogActions, ResponsiveDialog } from '@/components/ResponsiveDialog'
import { Button } from '@/components/ui/button'
import { Card } from '@/components/ui/card'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'
import { Skeleton } from '@/components/ui/skeleton'
import { cn } from '@/lib/utils'
import { api } from '../../api/client'
import { keys, useExpenses } from '../../api/queries'
import type { Expense, ExpenseCategory, PaymentMethod } from '../../api/types'
import { useAuth } from '../../auth-context'
import { formatMoney, METHOD_LABELS, parseAmount, toDateInput } from '../../format'
import { EXPENSE_LABELS } from './financeLabels'

type Period = 'month' | 'lastMonth' | 'year' | 'custom'

const PERIODS: { value: Period; label: string }[] = [
  { value: 'month', label: 'Bu ay' },
  { value: 'lastMonth', label: 'Geçen ay' },
  { value: 'year', label: 'Bu yıl' },
  { value: 'custom', label: 'Tarih seç' },
]

const METHODS: PaymentMethod[] = ['Cash', 'Card', 'Iban']

function periodRange(period: Exclude<Period, 'custom'>, now: Date): [string, string] {
  const y = now.getFullYear()
  const m = now.getMonth()
  switch (period) {
    case 'month':
      return [toDateInput(new Date(y, m, 1)), toDateInput(new Date(y, m + 1, 0))]
    case 'lastMonth':
      return [toDateInput(new Date(y, m - 1, 1)), toDateInput(new Date(y, m, 0))]
    case 'year':
      return [toDateInput(new Date(y, 0, 1)), toDateInput(new Date(y, 11, 31))]
  }
}

/** Giderler: kira, fatura, maaş... Nakit ödenenler açık kasadan düşer. */
export default function ExpensesView() {
  const { isAdmin } = useAuth()
  const [now] = useState(() => new Date())
  const [period, setPeriod] = useState<Period>('month')
  const [custom, setCustom] = useState<[string, string]>(() => periodRange('month', now))
  const [from, to] = period === 'custom' ? custom : periodRange(period, now)
  const expenses = useExpenses(from, to)
  const [editing, setEditing] = useState<Expense | 'new' | null>(null)

  const data = expenses.data
  const max = Math.max(...(data?.byCategory.map((c) => c.total) ?? [0]), 0)

  return (
    <div className="flex flex-col gap-4">
      <div className="flex flex-wrap items-center gap-2">
        {PERIODS.map((p) => (
          <Button key={p.value} variant={period === p.value ? 'default' : 'secondary'} className="h-10" onClick={() => setPeriod(p.value)}>
            {p.label}
          </Button>
        ))}
        <Button className="ml-auto h-10" onClick={() => setEditing('new')}>
          <Plus /> Gider ekle
        </Button>
      </div>
      {period === 'custom' && (
        <div className="flex flex-wrap items-center gap-2">
          <Input type="date" className="h-10 w-auto" aria-label="Başlangıç" value={custom[0]} onChange={(e) => e.target.value && setCustom([e.target.value, custom[1]])} />
          <span className="text-muted-foreground">–</span>
          <Input
            type="date"
            className="h-10 w-auto"
            aria-label="Bitiş"
            value={custom[1]}
            min={custom[0]}
            onChange={(e) => e.target.value && setCustom([custom[0], e.target.value])}
          />
        </div>
      )}

      {expenses.isPending && <Skeleton className="h-48 rounded-xl" />}
      {expenses.isError && <p className="text-destructive">Giderler alınamadı: {expenses.error.message}</p>}

      {data && (
        <div className={cn('flex flex-col gap-4', expenses.isPlaceholderData && 'opacity-60')}>
          <Card className="gap-3 p-5">
            <div className="flex items-baseline justify-between gap-2">
              <span className="text-muted-foreground">Toplam gider</span>
              <span className="text-2xl font-semibold tabular-nums">{formatMoney(data.total)}</span>
            </div>
            {data.byCategory.map((c) => (
              <div key={c.category} className="flex flex-col gap-1">
                <div className="flex justify-between text-sm">
                  <span>{EXPENSE_LABELS[c.category]}</span>
                  <span className="tabular-nums">{formatMoney(c.total)}</span>
                </div>
                <div className="h-2 overflow-hidden rounded-full bg-muted">
                  <div className="h-full rounded-full bg-primary/70" style={{ width: `${max > 0 ? (c.total / max) * 100 : 0}%` }} />
                </div>
              </div>
            ))}
          </Card>

          {data.expenses.length === 0 ? (
            <p className="rounded-xl border border-dashed p-8 text-center text-muted-foreground">Bu dönemde gider yok.</p>
          ) : (
            <Card className="gap-0 divide-y overflow-hidden py-0">
              {data.expenses.map((e) => (
                <button
                  key={e.id}
                  type="button"
                  disabled={!isAdmin}
                  className="flex items-center gap-3 px-4 py-3 text-left enabled:hover:bg-muted/50"
                  onClick={() => setEditing(e)}
                >
                  <span className="w-12 shrink-0 text-sm text-muted-foreground tabular-nums">
                    {new Date(`${e.date}T12:00:00`).toLocaleDateString('tr-TR', { day: '2-digit', month: '2-digit' })}
                  </span>
                  <span className="min-w-0 flex-1">
                    <span className="block font-medium">{EXPENSE_LABELS[e.category]}</span>
                    <span className="block truncate text-sm text-muted-foreground">
                      {METHOD_LABELS[e.method]}
                      {e.description && ` · ${e.description}`}
                      {e.createdBy && ` · ${e.createdBy}`}
                    </span>
                  </span>
                  <span className="shrink-0 font-medium tabular-nums">{formatMoney(e.amount)}</span>
                </button>
              ))}
            </Card>
          )}
          {!isAdmin && data.expenses.length > 0 && <p className="text-xs text-muted-foreground">Gider düzeltme ve silme yalnızca yöneticidedir.</p>}
        </div>
      )}

      {editing && <ExpenseDialog expense={editing === 'new' ? null : editing} today={toDateInput(now)} onClose={() => setEditing(null)} />}
    </div>
  )
}

function ExpenseDialog({ expense, today, onClose }: { expense: Expense | null; today: string; onClose: () => void }) {
  const queryClient = useQueryClient()
  const [date, setDate] = useState(expense?.date ?? today)
  const [category, setCategory] = useState<ExpenseCategory>(expense?.category ?? 'Rent')
  const [amount, setAmount] = useState(expense ? String(expense.amount) : '')
  const [method, setMethod] = useState<PaymentMethod>(expense?.method ?? 'Cash')
  const [description, setDescription] = useState(expense?.description ?? '')
  const value = parseAmount(amount)

  const done = (message: string) => {
    void queryClient.invalidateQueries({ queryKey: keys.expenses })
    void queryClient.invalidateQueries({ queryKey: keys.cash })
    void queryClient.invalidateQueries({ queryKey: ['report'] })
    toast.success(message)
    onClose()
  }
  const save = useMutation({
    mutationFn: () => {
      const body = { date, category, amount: value, method, description: description.trim() || null }
      return expense ? api.put<Expense>(`/expenses/${expense.id}`, body) : api.post<Expense>('/expenses', body)
    },
    onSuccess: () => done(expense ? 'Gider güncellendi' : 'Gider eklendi'),
  })
  const remove = useMutation({ mutationFn: () => api.delete(`/expenses/${expense!.id}`), onSuccess: () => done('Gider silindi') })

  function submit(e: FormEvent) {
    e.preventDefault()
    save.mutate()
  }

  return (
    <ResponsiveDialog open onOpenChange={(open) => !open && onClose()} title={expense ? 'Gideri düzenle' : 'Gider ekle'}>
      <form className="flex flex-col gap-4" onSubmit={submit}>
        <div className="flex flex-col gap-1.5">
          <Label>Tür</Label>
          <div className="grid grid-cols-3 gap-1.5">
            {(Object.keys(EXPENSE_LABELS) as ExpenseCategory[]).map((c) => (
              <Button key={c} type="button" variant={category === c ? 'default' : 'outline'} className="h-10 px-2 text-sm" onClick={() => setCategory(c)}>
                {EXPENSE_LABELS[c]}
              </Button>
            ))}
          </div>
        </div>
        <div className="grid grid-cols-2 gap-3">
          <div className="flex flex-col gap-1.5">
            <Label htmlFor="expense-amount">Tutar (₺)</Label>
            <Input id="expense-amount" inputMode="decimal" className="h-11 text-base" value={amount} onChange={(e) => setAmount(e.target.value)} />
          </div>
          <div className="flex flex-col gap-1.5">
            <Label htmlFor="expense-date">Tarih</Label>
            <Input id="expense-date" type="date" className="h-11" value={date} onChange={(e) => e.target.value && setDate(e.target.value)} />
          </div>
        </div>
        <div className="flex flex-col gap-1.5">
          <Label>Ödeme</Label>
          <div className="grid grid-cols-3 gap-2">
            {METHODS.map((m) => (
              <Button key={m} type="button" variant={method === m ? 'default' : 'outline'} className="h-10" onClick={() => setMethod(m)}>
                {METHOD_LABELS[m]}
              </Button>
            ))}
          </div>
          {method === 'Cash' && <p className="text-xs text-muted-foreground">Nakit giderler açık kasadan düşülür.</p>}
        </div>
        <div className="flex flex-col gap-1.5">
          <Label htmlFor="expense-description">Açıklama (isteğe bağlı)</Label>
          <Input id="expense-description" className="h-11" maxLength={300} value={description} onChange={(e) => setDescription(e.target.value)} />
        </div>
        {expense && (
          <ConfirmButton variant="outline" className="h-10 text-destructive" onConfirm={() => remove.mutate()} disabled={remove.isPending}>
            Gideri sil
          </ConfirmButton>
        )}
        <DialogActions>
          <Button type="button" variant="outline" className="h-12" onClick={onClose}>
            Vazgeç
          </Button>
          <Button className="h-12" disabled={!(value > 0) || save.isPending}>
            Kaydet
          </Button>
        </DialogActions>
      </form>
    </ResponsiveDialog>
  )
}
