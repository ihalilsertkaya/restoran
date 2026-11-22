import { Banknote, Check, CreditCard, Landmark, Minus, NotebookPen, Plus, Search } from 'lucide-react'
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
import type { AccountSummary, Order, OrderItem, PaymentMethod } from '../../api/types'
import { useAuth } from '../../auth-context'
import { formatMoney, METHOD_LABELS, parseAmount } from '../../format'

const CASH_NOTES = [50, 100, 200, 500, 1000]
const SPLITS = [2, 3, 4]

const METHOD_ICONS = { Cash: Banknote, Card: CreditCard, Iban: Landmark, Debt: NotebookPen, Online: CreditCard }

const roundUp = (value: number) => Math.ceil(value * 100) / 100

type Mode = 'amount' | 'items'

const unsettled = (i: OrderItem) => i.quantity - i.settledQuantity
/** Ayrı ödenebilecek kalemler: iptal ve ikram hariç, ödenmemiş adedi olanlar. */
const isPayable = (i: OrderItem) => !i.isCancelled && !i.isComplimentary && unsettled(i) > 0

/**
 * Seçilen ürünler için alınacak tutar: kalan tutar, ödenmemiş ürünlerin değerine oranla paylaştırılır.
 * Sunucudaki Order.AmountForItems ile aynı kural (önizleme); belirleyici olan sunucudur.
 */
function itemsAmount(order: Order, selection: Record<number, number>) {
  const payable = order.items.filter(isPayable)
  const total = payable.reduce((sum, i) => sum + i.unitPrice * unsettled(i), 0)
  const selected = payable.reduce((sum, i) => sum + i.unitPrice * (selection[i.id] ?? 0), 0)
  if (selected <= 0 || total <= 0) return 0
  if (selected >= total) return order.remaining
  return Math.min(order.remaining, Math.round((order.remaining * selected) / total * 100 + 1e-9) / 100)
}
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
  const payable = order.items.filter(isPayable)
  const [mode, setMode] = useState<Mode>('amount')
  const [selection, setSelection] = useState<Record<number, number>>({})
  const [method, setMethod] = useState<PaymentMethod>('Cash')
  const [amount, setAmount] = useState(toInput(order.remaining))
  const [received, setReceived] = useState('')
  const [customer, setCustomer] = useState<AccountSummary | null>(null)

  // Veresiye sadece kasa ve yöneticide.
  const methods: PaymentMethod[] = isCashier ? ['Cash', 'Card', 'Iban', 'Debt'] : ['Cash', 'Card', 'Iban']
  const byItems = mode === 'items'
  const value = byItems ? itemsAmount(order, selection) : parseAmount(amount)
  const valid = value > 0 && value <= order.remaining && (method !== 'Debt' || customer !== null)
  const change = method === 'Cash' && received ? parseAmount(received) - value : null

  function pay() {
    const accountId = method === 'Debt' ? customer!.id : undefined
    const entries = Object.entries(selection)
      .filter(([, quantity]) => quantity > 0)
      .map(([itemId, quantity]) => ({ itemId: Number(itemId), quantity }))
    mutation.mutate(
      () => (byItems ? orderApi.payItems(order.id, entries, method, accountId) : orderApi.pay(order.id, value, method, accountId)),
      {
        onSuccess: (updated) => {
          const paid = byItems ? updated.payments[updated.payments.length - 1]?.amount ?? value : value
          toast.success(
            method === 'Debt'
              ? `${formatMoney(paid)} ${customer!.name} hesabına yazıldı`
              : `${formatMoney(paid)} ${METHOD_LABELS[method].toLocaleLowerCase('tr')} ödeme alındı`,
          )
          if (updated.status !== 'Paid') {
            // Ürüne göre ödemede sıradaki misafir için pencere açık kalır.
            if (!byItems) return onClose()
            setSelection({})
            setReceived('')
            return
          }
          // Peşin ödenen paket siparişte ürünler henüz mutfağa gitmemiş olabilir: kapanırken gönderilir.
          if (updated.hasKitchenChanges)
            orderApi.sendToKitchen(order.id).then(
              () => toast.success('Mutfağa gönderildi'),
              (e: Error) => toast.error(`Mutfağa gönderilemedi: ${e.message}`),
            )
          navigate('/')
        },
      },
    )
  }

  return (
    <>
      <div className="flex items-center justify-between rounded-xl bg-muted px-4 py-3">
        <span className="text-muted-foreground">Kalan</span>
        <span className="text-2xl font-bold tabular-nums">{formatMoney(order.remaining)}</span>
      </div>

      {payable.length > 0 && (
        <ToggleGroup
          type="single"
          variant="outline"
          value={mode}
          onValueChange={(v) => v && setMode(v as Mode)}
          className="grid w-full grid-cols-2 gap-2"
          spacing={2}
        >
          {([['amount', 'Tutar gir'], ['items', 'Ürüne göre öde']] as const).map(([m, label]) => (
            <ToggleGroupItem
              key={m}
              value={m}
              className="h-11 rounded-lg data-[state=on]:border-primary data-[state=on]:bg-primary data-[state=on]:text-primary-foreground"
            >
              {label}
            </ToggleGroupItem>
          ))}
        </ToggleGroup>
      )}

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

      {byItems ? (
        <>
          <ItemPicker items={payable} selection={selection} onChange={(id, quantity) => setSelection((s) => ({ ...s, [id]: quantity }))} />
          <div className="flex items-center justify-between rounded-xl border border-primary/30 bg-primary/5 px-4 py-3">
            <span className="text-muted-foreground">Seçilen ürünlerin tutarı</span>
            <span className="text-2xl font-bold tabular-nums">{formatMoney(value)}</span>
          </div>
        </>
      ) : (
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
      )}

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
          {byItems ? 'Kapat' : 'Vazgeç'}
        </Button>
        <Button className="h-12 text-base" onClick={pay} disabled={!valid || mutation.isPending}>
          {method === 'Debt' && !customer
            ? 'Müşteri seçin'
            : byItems && value === 0
              ? 'Ürün seçin'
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

/** Ödenecek ürünleri seç: her satırda adet ayarı, "Tümü" ile satırın ödenmemiş tüm adedi. */
function ItemPicker({
  items,
  selection,
  onChange,
}: {
  items: OrderItem[]
  selection: Record<number, number>
  onChange: (itemId: number, quantity: number) => void
}) {
  return (
    <ul className="flex shrink-0 flex-col divide-y rounded-xl border">
      {items.map((item) => {
        const max = unsettled(item)
        const picked = Math.min(selection[item.id] ?? 0, max)
        return (
          <li key={item.id} className={cn('flex items-center gap-2 px-3 py-2', picked > 0 && 'bg-primary/5')}>
            <div className="min-w-0 flex-1">
              <p className="truncate font-medium">{item.productName}</p>
              <p className="truncate text-xs text-muted-foreground">
                {formatMoney(item.unitPrice)} × {max}
                {item.options && ` · ${item.options}`}
                {item.settledQuantity > 0 && ` · ${item.settledQuantity} adet ödendi`}
                {item.note && ` · ${item.note}`}
              </p>
            </div>
            <div className="flex items-center rounded-lg border">
              <Button variant="ghost" size="icon-lg" onClick={() => onChange(item.id, picked - 1)} disabled={picked <= 0} aria-label="Azalt">
                <Minus />
              </Button>
              <span className="w-6 text-center font-bold tabular-nums">{picked}</span>
              <Button variant="ghost" size="icon-lg" onClick={() => onChange(item.id, picked + 1)} disabled={picked >= max} aria-label="Artır">
                <Plus />
              </Button>
            </div>
            <Button
              variant={picked === max ? 'default' : 'outline'}
              className="h-10 px-3"
              onClick={() => onChange(item.id, picked === max ? 0 : max)}
            >
              Tümü
            </Button>
          </li>
        )
      })}
    </ul>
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
