import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Banknote, CreditCard, Landmark } from 'lucide-react'
import { useState, type FormEvent } from 'react'
import { toast } from 'sonner'
import { DialogActions, ResponsiveDialog } from '@/components/ResponsiveDialog'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'
import { ToggleGroup, ToggleGroupItem } from '@/components/ui/toggle-group'
import { api } from '../../api/client'
import { keys } from '../../api/queries'
import type { AccountDetail, AccountKind, EntryKind, PaymentMethod } from '../../api/types'
import { formatMoney, parseAmount, toDateInput } from '../../format'

const METHODS = [
  { value: 'Cash', label: 'Nakit', icon: Banknote },
  { value: 'Card', label: 'Kart', icon: CreditCard },
  { value: 'Iban', label: 'IBAN', icon: Landmark },
] as const

interface Props {
  accountId: number
  accountKind: AccountKind
  /** null iken pencere kapalı. */
  entryKind: EntryKind | null
  title: string
  onClose: () => void
}

/** Tahsilat / borç / alım / ödeme kaydı. */
export function EntryDialog({ accountId, accountKind, entryKind, title, onClose }: Props) {
  return (
    <ResponsiveDialog open={entryKind !== null} onOpenChange={(o) => !o && onClose()} title={title}>
      {entryKind && <EntryForm accountId={accountId} accountKind={accountKind} entryKind={entryKind} onClose={onClose} />}
    </ResponsiveDialog>
  )
}

function EntryForm({ accountId, accountKind, entryKind, onClose }: Omit<Props, 'title'> & { entryKind: EntryKind }) {
  const queryClient = useQueryClient()
  const [amount, setAmount] = useState('')
  const [method, setMethod] = useState<PaymentMethod>('Cash')
  const [description, setDescription] = useState('')
  const [today] = useState(() => toDateInput(new Date()))
  const [date, setDate] = useState(today)

  const isPayment = entryKind === 'Payment'
  const value = parseAmount(amount)

  const save = useMutation({
    mutationFn: () =>
      api.post<AccountDetail>(`/accounts/${accountId}/entries`, {
        kind: entryKind,
        amount: value,
        method: isPayment ? method : null,
        description,
        // Bugün seçiliyse saat de kaydedilsin; geçmiş bir gün seçildiyse öğlen olarak yazılır.
        date: date === today ? null : new Date(`${date}T12:00:00`).toISOString(),
      }),
    onSuccess: (detail) => {
      queryClient.setQueryData(keys.account(accountId), detail)
      queryClient.invalidateQueries({ queryKey: ['accounts'] })
      toast.success(`${formatMoney(value)} kaydedildi`)
      onClose()
    },
  })

  function submit(e: FormEvent) {
    e.preventDefault()
    save.mutate()
  }

  const placeholder =
    accountKind === 'Supplier' && !isPayment ? 'Ör. 20 kg kuzu eti' : isPayment ? 'İsteğe bağlı' : 'Ör. geçen haftaki hesap'

  return (
    <form className="flex flex-col gap-4" onSubmit={submit}>
      <div className="flex flex-col gap-1.5">
        <Label htmlFor="entry-amount">Tutar</Label>
        <Input
          id="entry-amount"
          inputMode="decimal"
          className="h-14 text-2xl font-bold"
          value={amount}
          onChange={(e) => setAmount(e.target.value)}
          autoFocus
          required
        />
      </div>

      {isPayment && (
        <ToggleGroup
          type="single"
          variant="outline"
          spacing={2}
          value={method}
          onValueChange={(v) => v && setMethod(v as PaymentMethod)}
          className="grid w-full grid-cols-3"
        >
          {METHODS.map(({ value: m, label, icon: Icon }) => (
            <ToggleGroupItem
              key={m}
              value={m}
              className="h-12 rounded-lg data-[state=on]:border-primary data-[state=on]:bg-primary data-[state=on]:text-primary-foreground"
            >
              <Icon /> {label}
            </ToggleGroupItem>
          ))}
        </ToggleGroup>
      )}

      <div className="flex flex-col gap-1.5">
        <Label htmlFor="entry-desc">Açıklama</Label>
        <Input id="entry-desc" className="h-12 text-base" placeholder={placeholder} value={description} onChange={(e) => setDescription(e.target.value)} />
      </div>

      <div className="flex flex-col gap-1.5">
        <Label htmlFor="entry-date">Tarih</Label>
        <Input id="entry-date" type="date" className="h-12 text-base" value={date} max={today} onChange={(e) => setDate(e.target.value)} required />
      </div>

      <DialogActions>
        <Button type="button" variant="outline" className="h-12 text-base" onClick={onClose}>
          Vazgeç
        </Button>
        <Button className="h-12 text-base" disabled={!(value > 0) || save.isPending}>
          Kaydet
        </Button>
      </DialogActions>
    </form>
  )
}
