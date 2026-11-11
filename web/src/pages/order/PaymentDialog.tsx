import { Banknote, Check, CreditCard, Landmark, NotebookPen, Plus, Search } from 'lucide-react'
import { useState } from 'react'
import { useNavigate } from 'react-router'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { toast } from 'sonner'
import { DialogActions, ResponsiveDialog } from '@/components/ResponsiveDialog'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'
import { ToggleGroup, ToggleGroupItem } from '@/components/ui/toggle-group'
import { cn } from '@/lib/utils'
import { api } from '../../api/client'
import { keys, orderApi, useAccounts, useOrderMutation } from '../../api/queries'
import type { AccountSummary, Order, PaymentMethod } from '../../api/types'
import { useAuth } from '../../auth-context'
import { formatMoney, METHOD_LABELS, parseAmount } from '../../format'

const CASH_NOTES = [50, 100, 200, 500, 1000]
const SPLITS = [2, 3, 4]

const METHOD_ICONS = { Cash: Banknote, Card: CreditCard, Iban: Landmark, Debt: NotebookPen }

const roundUp = (value: number) => Math.ceil(value * 100) / 100
const toInput = (value: number) => String(value).replace('.', ',')

export function PaymentDialog({ order, open, onClose }: { order: Order; open: boolean; onClose: () => void }) {
  return (
    <ResponsiveDialog open={open} onOpenChange={(o) => !o && onClose()} title="Ödeme al">
      <PaymentForm order={order} onClose={onClose} />
    </ResponsiveDialog>
  )
}

function PaymentForm({ order, onClose }: { order: Order; onClose: () => void }) {
  const mutation = useOrderMutation()
  const navigate = useNavigate()
  const { isCashier } = useAuth()
  const [method, setMethod] = useState<PaymentMethod>('Cash')
  const [amount, setAmount] = useState(toInput(order.remaining))
  const [received, setReceived] = useState('')
  const [customer, setCustomer] = useState<AccountSummary | null>(null)

  // Veresiye sadece kasa ve yöneticide.
  const methods: PaymentMethod[] = isCashier ? ['Cash', 'Card', 'Iban', 'Debt'] : ['Cash', 'Card', 'Iban']
  const value = parseAmount(amount)
  const valid = value > 0 && value <= order.remaining && (method !== 'Debt' || customer !== null)
  const change = method === 'Cash' && received ? parseAmount(received) - value : null

  function pay() {
    mutation.mutate(() => orderApi.pay(order.id, value, method, method === 'Debt' ? customer!.id : undefined), {
      onSuccess: (updated) => {
        toast.success(
          method === 'Debt'
            ? `${formatMoney(value)} ${customer!.name} hesabına yazıldı`
            : `${formatMoney(value)} ${METHOD_LABELS[method].toLocaleLowerCase('tr')} ödeme alındı`,
        )
        if (updated.status !== 'Paid') return onClose()
        // Peşin ödenen paket siparişte ürünler henüz mutfağa gitmemiş olabilir: kapanırken gönderilir.
        if (updated.hasKitchenChanges)
          orderApi.sendToKitchen(order.id).then(
            () => toast.success('Mutfağa gönderildi'),
            (e: Error) => toast.error(`Mutfağa gönderilemedi: ${e.message}`),
          )
        navigate('/')
      },
    })
  }

  return (
    <>
      <div className="flex items-center justify-between rounded-xl bg-muted px-4 py-3">
        <span className="text-muted-foreground">Kalan</span>
        <span className="text-2xl font-bold tabular-nums">{formatMoney(order.remaining)}</span>
      </div>

      <ToggleGroup
        type="single"
        variant="outline"
        value={method}
        onValueChange={(v) => v && setMethod(v as PaymentMethod)}
        className={cn('grid w-full gap-2', methods.length === 4 ? 'grid-cols-2' : 'grid-cols-3')}
        spacing={2}
      >
        {methods.map((m) => {
          const Icon = METHOD_ICONS[m]
          return (
            <ToggleGroupItem
              key={m}
              value={m}
              className="h-12 rounded-lg text-base data-[state=on]:border-primary data-[state=on]:bg-primary data-[state=on]:text-primary-foreground"
            >
              <Icon /> {m === 'Debt' ? 'Borca yaz' : METHOD_LABELS[m]}
            </ToggleGroupItem>
          )
        })}
      </ToggleGroup>

      {method === 'Debt' && <CustomerPicker selected={customer} onSelect={setCustomer} />}

      <div className="flex flex-col gap-2">
        <Label htmlFor="pay-amount">{method === 'Debt' ? 'Borca yazılacak tutar' : 'Ödenecek tutar'}</Label>
        <Input id="pay-amount" inputMode="decimal" className="h-14 text-2xl font-bold" value={amount} onChange={(e) => setAmount(e.target.value)} />
        <div className="grid grid-cols-4 gap-2">
          <Button variant="outline" className="h-11" onClick={() => setAmount(toInput(order.remaining))}>
            Tamamı
          </Button>
          {SPLITS.map((n) => (
            <Button key={n} variant="outline" className="h-11" onClick={() => setAmount(toInput(roundUp(order.remaining / n)))}>
              1/{n}
            </Button>
          ))}
        </div>
      </div>

      {method === 'Cash' && (
        <div className="flex flex-col gap-2">
          <Label htmlFor="pay-received">Müşteriden alınan (para üstü için)</Label>
          <Input
            id="pay-received"
            inputMode="decimal"
            className="h-12 text-lg"
            placeholder="İsteğe bağlı"
            value={received}
            onChange={(e) => setReceived(e.target.value)}
          />
          <div className="grid grid-cols-5 gap-2">
            {CASH_NOTES.map((note) => (
              <Button key={note} variant="outline" className="h-11 px-1" onClick={() => setReceived(String(note))}>
                {note}
              </Button>
            ))}
          </div>
        </div>
      )}

      {change !== null && !Number.isNaN(change) && (
        <div
          className={cn(
            'flex items-center justify-between rounded-xl px-4 py-3 font-medium',
            change >= 0 ? 'bg-success/10 text-success' : 'bg-occupied text-occupied-foreground',
          )}
        >
          <span>{change >= 0 ? 'Para üstü' : 'Eksik'}</span>
          <span className="text-2xl font-bold tabular-nums">{formatMoney(Math.abs(change))}</span>
        </div>
      )}

      <DialogActions>
        <Button variant="outline" className="h-12 text-base" onClick={onClose}>
          Vazgeç
        </Button>
        <Button className="h-12 text-base" onClick={pay} disabled={!valid || mutation.isPending}>
          {method === 'Debt' && !customer
            ? 'Müşteri seçin'
            : !valid
              ? 'Tutar geçersiz'
              : method === 'Debt'
                ? `${formatMoney(value)} borca yaz`
                : `${formatMoney(value)} al`}
        </Button>
      </DialogActions>
    </>
  )
}

/** Veresiye için müşteri arama / seçme; listede yoksa yazılan adla yeni müşteri açılır. */
function CustomerPicker({ selected, onSelect }: { selected: AccountSummary | null; onSelect: (c: AccountSummary) => void }) {
  const customers = useAccounts('Customer')
  const queryClient = useQueryClient()
  const [search, setSearch] = useState('')
  const create = useMutation({
    mutationFn: (name: string) => api.post<AccountSummary>('/accounts', { kind: 'Customer', name }),
    onSuccess: (created) => {
      queryClient.invalidateQueries({ queryKey: keys.accounts('Customer') })
      onSelect(created)
      setSearch('')
    },
  })

  const query = search.trim().toLocaleLowerCase('tr')
  const list = (customers.data ?? []).filter((c) => !query || c.name.toLocaleLowerCase('tr').includes(query))
  const exact = list.some((c) => c.name.toLocaleLowerCase('tr') === query)

  return (
    <div className="flex flex-col gap-2 rounded-xl border p-3">
      <div className="relative">
        <Search className="absolute top-1/2 left-3 size-4 -translate-y-1/2 text-muted-foreground" />
        <Input className="h-11 pl-9 text-base" placeholder="Müşteri ara ya da yeni ad yaz" value={search} onChange={(e) => setSearch(e.target.value)} />
      </div>
      <div className="flex max-h-48 flex-col gap-1 overflow-y-auto">
        {list.map((c) => (
          <button
            key={c.id}
            onClick={() => onSelect(c)}
            className={cn(
              'flex items-center justify-between rounded-lg px-3 py-2.5 text-left hover:bg-muted',
              selected?.id === c.id && 'bg-primary/10 text-primary',
            )}
          >
            <span className="flex items-center gap-2 font-medium">
              {selected?.id === c.id && <Check className="size-4" />}
              {c.name}
            </span>
            {c.balance > 0 && <span className="text-sm text-muted-foreground tabular-nums">Borç {formatMoney(c.balance)}</span>}
          </button>
        ))}
        {query && !exact && (
          <Button variant="secondary" className="h-11 justify-start" onClick={() => create.mutate(search.trim())} disabled={create.isPending}>
            <Plus /> “{search.trim()}” adında yeni müşteri ekle
          </Button>
        )}
        {!query && list.length === 0 && <p className="py-3 text-center text-sm text-muted-foreground">Henüz müşteri yok. Adını yazarak ekleyin.</p>}
      </div>
    </div>
  )
}
