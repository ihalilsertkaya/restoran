import { useMutation, useQueryClient } from '@tanstack/react-query'
import { ArrowDownLeft, ArrowLeft, ArrowUpRight, Pencil, Phone, Trash2 } from 'lucide-react'
import { useState } from 'react'
import { useNavigate, useParams } from 'react-router'
import { ConfirmButton } from '@/components/ConfirmButton'
import { Button } from '@/components/ui/button'
import { Card } from '@/components/ui/card'
import { Skeleton } from '@/components/ui/skeleton'
import { cn } from '@/lib/utils'
import { api } from '../../api/client'
import { keys, useAccount } from '../../api/queries'
import type { AccountDetail, AccountEntry, AccountKind, EntryKind } from '../../api/types'
import { formatMoney, METHOD_LABELS } from '../../format'
import { AccountFormDialog } from './AccountFormDialog'
import { EntryDialog } from './EntryDialog'
import { KIND_TEXT } from './labels'

/** Hesap türüne göre buton ve hareket adları. */
const ENTRY_TEXT: Record<AccountKind, Record<EntryKind, { action: string; label: string }>> = {
  Customer: {
    Payment: { action: 'Tahsilat al', label: 'Tahsilat' },
    Charge: { action: 'Borç ekle', label: 'Borç' },
  },
  Supplier: {
    Charge: { action: 'Alım ekle', label: 'Alım' },
    Payment: { action: 'Ödeme yap', label: 'Ödeme' },
  },
}

export default function AccountPage() {
  const id = Number(useParams().id)
  const detail = useAccount(id)
  const navigate = useNavigate()
  const [entryKind, setEntryKind] = useState<EntryKind | null>(null)
  const [editing, setEditing] = useState(false)

  if (detail.isPending) return <Skeleton className="mx-auto h-96 max-w-3xl rounded-xl" />
  if (detail.isError) return <p className="text-destructive">Hesap yüklenemedi: {detail.error.message}</p>

  const { account, entries } = detail.data
  const kind = account.kind
  // Müşteride önce tahsilat, tedarikçide önce alım en sık kullanılan işlemdir.
  const actions: EntryKind[] = kind === 'Customer' ? ['Payment', 'Charge'] : ['Charge', 'Payment']

  return (
    <div className="mx-auto flex max-w-3xl flex-col gap-4">
      <div className="flex items-center gap-2">
        <Button variant="ghost" size="icon-lg" onClick={() => navigate(`/finance?kind=${kind}`)} aria-label="Listeye dön">
          <ArrowLeft />
        </Button>
        <div className="min-w-0 flex-1">
          <h1 className="truncate text-xl font-semibold">{account.name}</h1>
          <p className="text-sm text-muted-foreground">
            {kind === 'Customer' ? 'Müşteri' : 'Tedarikçi'}
            {account.phone && (
              <>
                {' · '}
                <a href={`tel:${account.phone}`} className="inline-flex items-center gap-1 underline-offset-2 hover:underline">
                  <Phone className="size-3" /> {account.phone}
                </a>
              </>
            )}
            {account.note && ` · ${account.note}`}
          </p>
        </div>
        <Button variant="outline" size="icon-lg" onClick={() => setEditing(true)} aria-label="Hesabı düzenle">
          <Pencil />
        </Button>
      </div>

      <Card className="gap-1 px-5 py-4">
        <span className="text-sm text-muted-foreground">{KIND_TEXT[kind].owes}</span>
        <span
          className={cn(
            'text-3xl font-bold tabular-nums',
            account.balance > 0 ? (kind === 'Customer' ? 'text-success' : 'text-destructive') : 'text-muted-foreground',
          )}
        >
          {formatMoney(account.balance)}
        </span>
        <span className="text-xs text-muted-foreground">
          Toplam {kind === 'Customer' ? 'borç' : 'alım'} {formatMoney(detail.data.totalCharges)} · Toplam{' '}
          {kind === 'Customer' ? 'tahsilat' : 'ödeme'} {formatMoney(detail.data.totalPayments)}
        </span>
      </Card>

      <div className="grid grid-cols-2 gap-2">
        {actions.map((k, i) => (
          <Button key={k} variant={i === 0 ? 'default' : 'outline'} className="h-12 text-base" onClick={() => setEntryKind(k)}>
            {k === 'Payment' ? <ArrowDownLeft /> : <ArrowUpRight />} {ENTRY_TEXT[kind][k].action}
          </Button>
        ))}
      </div>

      <Card className="gap-0 py-0">
        <h2 className="border-b px-4 py-3 font-semibold">Hareketler</h2>
        {entries.length === 0 ? (
          <p className="p-8 text-center text-muted-foreground">Henüz hareket yok.</p>
        ) : (
          <ul className="divide-y">
            {entries.map((e) => (
              <EntryRow key={e.id} accountId={account.id} kind={kind} entry={e} />
            ))}
          </ul>
        )}
      </Card>

      <EntryDialog accountId={account.id} accountKind={kind} entryKind={entryKind} title={entryKind ? ENTRY_TEXT[kind][entryKind].action : ''} onClose={() => setEntryKind(null)} />
      <AccountFormDialog kind={kind} account={account} open={editing} onClose={() => setEditing(false)} />
    </div>
  )
}

function EntryRow({ accountId, kind, entry }: { accountId: number; kind: AccountKind; entry: AccountEntry }) {
  const queryClient = useQueryClient()
  const remove = useMutation({
    mutationFn: () => api.delete<AccountDetail>(`/accounts/${accountId}/entries/${entry.id}`),
    onSuccess: (detail) => {
      queryClient.setQueryData(keys.account(accountId), detail)
      queryClient.invalidateQueries({ queryKey: ['accounts'] })
    },
  })

  const isPayment = entry.kind === 'Payment'
  const date = new Date(entry.date).toLocaleString('tr-TR', { day: '2-digit', month: 'short', hour: '2-digit', minute: '2-digit' })

  return (
    <li className="flex items-center gap-3 px-4 py-3">
      <span
        className={cn(
          'flex size-9 shrink-0 items-center justify-center rounded-full',
          isPayment ? 'bg-success/10 text-success' : 'bg-occupied text-occupied-foreground',
        )}
      >
        {isPayment ? <ArrowDownLeft className="size-4" /> : <ArrowUpRight className="size-4" />}
      </span>
      <div className="min-w-0 flex-1">
        <p className="truncate font-medium">{entry.description ?? ENTRY_TEXT[kind][entry.kind].label}</p>
        <p className="text-xs text-muted-foreground">
          {date} · {ENTRY_TEXT[kind][entry.kind].label}
          {entry.method && ` · ${METHOD_LABELS[entry.method]}`}
          {entry.createdBy && ` · ${entry.createdBy}`}
        </p>
      </div>
      <span className={cn('font-semibold tabular-nums', isPayment && 'text-success')}>
        {isPayment ? '−' : '+'}
        {formatMoney(entry.amount)}
      </span>
      {entry.orderId === null ? (
        <ConfirmButton
          variant="ghost"
          size="icon"
          className="data-[variant=destructive]:w-auto data-[variant=destructive]:px-2"
          confirmLabel="Sil?"
          onConfirm={() => remove.mutate()}
          aria-label="Hareketi sil"
        >
          <Trash2 />
        </ConfirmButton>
      ) : (
        <span className="w-8" />
      )}
    </li>
  )
}
