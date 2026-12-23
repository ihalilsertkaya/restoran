import { ChevronRight, Phone, Plus, Search } from 'lucide-react'
import { useState } from 'react'
import { useNavigate, useSearchParams } from 'react-router'
import { Button } from '@/components/ui/button'
import { Card } from '@/components/ui/card'
import { Input } from '@/components/ui/input'
import { Skeleton } from '@/components/ui/skeleton'
import { Tabs, TabsList, TabsTrigger } from '@/components/ui/tabs'
import { cn } from '@/lib/utils'
import { useAccounts } from '../../api/queries'
import type { AccountKind } from '../../api/types'
import { formatMoney } from '../../format'
import { AccountFormDialog } from './AccountFormDialog'
import { KIND_TEXT } from './labels'

export default function FinancePage() {
  const [params, setParams] = useSearchParams()
  const kind: AccountKind = params.get('kind') === 'Supplier' ? 'Supplier' : 'Customer'
  const customers = useAccounts('Customer')
  const suppliers = useAccounts('Supplier')
  const accounts = kind === 'Customer' ? customers : suppliers
  const navigate = useNavigate()
  const [search, setSearch] = useState('')
  const [creating, setCreating] = useState(false)

  const total = (list: typeof customers.data) => (list ?? []).reduce((sum, a) => sum + Math.max(0, a.balance), 0)
  const query = search.trim().toLocaleLowerCase('tr')
  const list = (accounts.data ?? []).filter((a) => !query || a.name.toLocaleLowerCase('tr').includes(query))

  return (
    <div className="mx-auto flex max-w-3xl flex-col gap-4">
      <div className="grid grid-cols-2 gap-3">
        <SummaryCard label="Alacağımız (müşteriler)" value={total(customers.data)} tone="success" />
        <SummaryCard label="Borcumuz (tedarikçiler)" value={total(suppliers.data)} tone="destructive" />
      </div>

      <Tabs value={kind} onValueChange={(v) => setParams({ view: 'accounts', kind: v })}>
        <TabsList className="grid h-11 w-full grid-cols-2">
          <TabsTrigger value="Customer" className="text-base">
            Müşteriler
          </TabsTrigger>
          <TabsTrigger value="Supplier" className="text-base">
            Tedarikçiler
          </TabsTrigger>
        </TabsList>
      </Tabs>

      <div className="flex gap-2">
        <div className="relative flex-1">
          <Search className="absolute top-1/2 left-3 size-4 -translate-y-1/2 text-muted-foreground" />
          <Input className="h-11 pl-9 text-base" placeholder={`${KIND_TEXT[kind].plural} içinde ara`} value={search} onChange={(e) => setSearch(e.target.value)} />
        </div>
        <Button className="h-11 px-4" onClick={() => setCreating(true)}>
          <Plus /> <span className="hidden sm:inline">Yeni {KIND_TEXT[kind].single}</span>
          <span className="sm:hidden">Yeni</span>
        </Button>
      </div>

      {accounts.isPending && <Skeleton className="h-48 rounded-xl" />}

      {accounts.data && list.length === 0 && (
        <p className="rounded-xl border bg-card p-8 text-center text-muted-foreground">
          {query ? 'Eşleşen hesap yok.' : `Henüz ${KIND_TEXT[kind].single} eklenmedi.`}
        </p>
      )}

      {list.length > 0 && (
        <Card className="gap-0 divide-y overflow-hidden py-0">
          {list.map((a) => (
            <button key={a.id} onClick={() => navigate(`/finance/${a.id}`)} className="flex items-center gap-3 px-4 py-3 text-left hover:bg-muted/50">
              <div className="min-w-0 flex-1">
                <p className="truncate font-medium">{a.name}</p>
                {a.phone && (
                  <p className="flex items-center gap-1 text-xs text-muted-foreground">
                    <Phone className="size-3" /> {a.phone}
                  </p>
                )}
              </div>
              <div className="text-right">
                <p className={cn('font-semibold tabular-nums', a.balance > 0 ? (kind === 'Customer' ? 'text-success' : 'text-destructive') : 'text-muted-foreground')}>
                  {formatMoney(a.balance)}
                </p>
                <p className="text-xs text-muted-foreground">{a.balance > 0 ? KIND_TEXT[kind].owes : a.balance < 0 ? 'Fazla ödeme' : 'Borç yok'}</p>
              </div>
              <ChevronRight className="size-4 text-muted-foreground" />
            </button>
          ))}
        </Card>
      )}

      <AccountFormDialog
        kind={kind}
        open={creating}
        onClose={() => setCreating(false)}
        onSaved={(id) => id && navigate(`/finance/${id}`)}
      />
    </div>
  )
}

function SummaryCard({ label, value, tone }: { label: string; value: number; tone: 'success' | 'destructive' }) {
  return (
    <Card className="gap-1 px-4 py-3">
      <span className="text-xs text-muted-foreground">{label}</span>
      <span className={cn('text-xl font-bold tabular-nums sm:text-2xl', tone === 'success' ? 'text-success' : 'text-destructive')}>
        {formatMoney(value)}
      </span>
    </Card>
  )
}
