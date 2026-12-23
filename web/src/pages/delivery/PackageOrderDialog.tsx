import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Phone, Search, UserPlus } from 'lucide-react'
import { useState } from 'react'
import { useNavigate } from 'react-router'
import { toast } from 'sonner'
import { ResponsiveDialog } from '@/components/ResponsiveDialog'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { Skeleton } from '@/components/ui/skeleton'
import { api } from '../../api/client'
import { orderApi } from '../../api/queries'
import type { Customer, CustomerLookup, Order } from '../../api/types'
import { formatMoney } from '../../format'
import { CustomerForm } from './CustomerForm'

const digits = (s: string) => s.replace(/\D/g, '')

/**
 * Telefonla paket sipariş: numara girilir, kayıtlı müşteri ve son siparişleri gelir; yoksa kaydedilir.
 * attachTo verilirse yeni sipariş açılmaz, müşteri o paket siparişe eklenir.
 */
export function PackageOrderDialog({ open, onClose, attachTo }: { open: boolean; onClose: () => void; attachTo?: Order }) {
  const [phone, setPhone] = useState('')
  const [searched, setSearched] = useState('')
  const [editing, setEditing] = useState(false)
  const navigate = useNavigate()
  const queryClient = useQueryClient()

  const lookup = useQuery({
    queryKey: ['customers', 'lookup', searched],
    queryFn: () => api.get<CustomerLookup>(`/customers/lookup?phone=${encodeURIComponent(searched)}`),
    enabled: digits(searched).length >= 7,
  })

  const start = useMutation({
    mutationFn: (customer: Customer | null) =>
      attachTo && customer ? api.post<Order>(`/orders/${attachTo.id}/customer`, { customerId: customer.id }) : orderApi.create('Takeaway', undefined, customer?.id),
    onSuccess: (order) => {
      void queryClient.invalidateQueries({ queryKey: ['orders'] })
      queryClient.setQueryData(['orders', order.id], order)
      close()
      if (attachTo) toast.success('Müşteri eklendi')
      else navigate(`/orders/${order.id}`)
    },
  })

  function close() {
    setPhone('')
    setSearched('')
    setEditing(false)
    onClose()
  }

  function search() {
    setEditing(false)
    setSearched(phone)
  }

  const found = lookup.data?.customer
  const notFound = lookup.data && !lookup.data.customer

  return (
    <ResponsiveDialog
      open={open}
      onOpenChange={(o) => !o && close()}
      title={attachTo ? 'Müşteri ekle' : 'Paket sipariş'}
      description="Müşterinin telefon numarasını girin."
    >
      <div className="flex flex-col gap-4 pb-2">
        <form
          className="flex gap-2"
          onSubmit={(e) => {
            e.preventDefault()
            search()
          }}
        >
          <div className="relative flex-1">
            <Phone className="pointer-events-none absolute top-1/2 left-3 size-4 -translate-y-1/2 text-muted-foreground" />
            <Input
              type="tel"
              inputMode="tel"
              autoFocus
              aria-label="Telefon"
              placeholder="0532 123 45 67"
              className="h-12 pl-9 text-lg"
              value={phone}
              onChange={(e) => {
                setPhone(e.target.value)
                // 10 hane girilince kendiliğinden aranır.
                if (digits(e.target.value).replace(/^0/, '').length === 10) setSearched(e.target.value)
              }}
            />
          </div>
          <Button className="h-12" disabled={digits(phone).length < 7}>
            <Search /> Ara
          </Button>
        </form>

        {lookup.isFetching && !lookup.data && <Skeleton className="h-28 rounded-xl" />}

        {found && !editing && (
          <div className="flex flex-col gap-3 rounded-xl border p-3">
            <div className="flex items-start justify-between gap-2">
              <div>
                <p className="font-semibold">{found.name}</p>
                <p className="text-sm text-muted-foreground">{found.phone}</p>
              </div>
              <Button variant="ghost" size="sm" onClick={() => setEditing(true)}>
                Düzenle
              </Button>
            </div>
            {(found.address || found.directions) && (
              <p className="text-sm">
                {found.address}
                {found.directions && <span className="block text-muted-foreground">{found.directions}</span>}
              </p>
            )}
            {found.note && <p className="rounded-md bg-amber-50 p-2 text-sm text-amber-900 dark:bg-amber-950 dark:text-amber-200">Not: {found.note}</p>}
            <p className="text-xs text-muted-foreground">
              {found.orderCount} sipariş · toplam {formatMoney(found.orderTotal)}
            </p>
            {lookup.data!.recentOrders.length > 0 && (
              <ul className="flex flex-col gap-1 border-t pt-2 text-sm">
                {lookup.data!.recentOrders.map((o) => (
                  <li key={o.id} className="flex justify-between gap-2">
                    <span className="min-w-0 truncate text-muted-foreground">
                      {new Date(o.openedAt).toLocaleDateString('tr-TR', { day: '2-digit', month: '2-digit' })} · {o.items || '—'}
                    </span>
                    <span className="shrink-0 tabular-nums">{formatMoney(o.total)}</span>
                  </li>
                ))}
              </ul>
            )}
            <Button className="h-12 text-base" onClick={() => start.mutate(found)} disabled={start.isPending}>
              {attachTo ? 'Bu müşteriyi ekle' : 'Sipariş aç'}
            </Button>
          </div>
        )}

        {found && editing && (
          <CustomerForm
            customer={found}
            submitLabel="Kaydet"
            onCancel={() => setEditing(false)}
            onSaved={() => {
              setEditing(false)
              void lookup.refetch()
            }}
          />
        )}

        {notFound && (
          <div className="flex flex-col gap-3">
            <p className="flex items-center gap-2 text-sm text-muted-foreground">
              <UserPlus className="size-4" /> Kayıtlı müşteri yok. Bilgileri girip kaydedin.
            </p>
            <CustomerForm
              key={searched}
              phone={searched}
              submitLabel={attachTo ? 'Kaydet ve ekle' : 'Kaydet ve sipariş aç'}
              onSaved={(customer) => start.mutate(customer)}
            />
          </div>
        )}

        {!attachTo && (
          <Button variant="ghost" className="h-10 text-muted-foreground" onClick={() => start.mutate(null)} disabled={start.isPending}>
            Müşterisiz paket sipariş aç
          </Button>
        )}
      </div>
    </ResponsiveDialog>
  )
}
