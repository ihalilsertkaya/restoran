import { useMutation } from '@tanstack/react-query'
import { useState, type FormEvent } from 'react'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'
import { api } from '../../api/client'
import type { Customer } from '../../api/types'

/** Yeni müşteri ya da düzenleme formu (telefon, ad, adres, tarif, not). */
export function CustomerForm({
  customer,
  phone,
  submitLabel,
  onSaved,
  onCancel,
}: {
  customer?: Customer | null
  phone?: string
  submitLabel: string
  onSaved: (customer: Customer) => void
  onCancel?: () => void
}) {
  const [form, setForm] = useState({
    phone: customer?.phone ?? phone ?? '',
    name: customer?.name ?? '',
    address: customer?.address ?? '',
    directions: customer?.directions ?? '',
    note: customer?.note ?? '',
  })
  const set = (key: keyof typeof form) => (value: string) => setForm((f) => ({ ...f, [key]: value }))
  const save = useMutation({
    mutationFn: () => {
      const body = { ...form, address: form.address || null, directions: form.directions || null, note: form.note || null }
      return customer ? api.put<Customer>(`/customers/${customer.id}`, body) : api.post<Customer>('/customers', body)
    },
    onSuccess: onSaved,
  })

  function submit(e: FormEvent) {
    e.preventDefault()
    save.mutate()
  }

  return (
    <form className="flex flex-col gap-3" onSubmit={submit}>
      <div className="grid grid-cols-2 gap-3">
        <Field id="c-phone" label="Telefon" value={form.phone} onChange={set('phone')} type="tel" required />
        <Field id="c-name" label="Ad soyad" value={form.name} onChange={set('name')} required autoFocus={!!phone && !customer} />
      </div>
      <Field id="c-address" label="Adres" value={form.address} onChange={set('address')} />
      <Field id="c-directions" label="Adres tarifi" value={form.directions} onChange={set('directions')} placeholder="Ör. eczanenin üstü, 3. kat" />
      <Field id="c-note" label="Not" value={form.note} onChange={set('note')} placeholder="Ör. acı sevmez, zili çalmayın" />
      <div className="grid grid-cols-2 gap-2">
        {onCancel ? (
          <Button type="button" variant="outline" className="h-12" onClick={onCancel}>
            Vazgeç
          </Button>
        ) : (
          <span />
        )}
        <Button className="h-12" disabled={save.isPending || form.name.trim().length < 2 || form.phone.replace(/\D/g, '').length < 7}>
          {submitLabel}
        </Button>
      </div>
    </form>
  )
}

function Field({
  id,
  label,
  value,
  onChange,
  ...props
}: { id: string; label: string; value: string; onChange: (v: string) => void } & Omit<React.ComponentProps<typeof Input>, 'value' | 'onChange' | 'id'>) {
  return (
    <div className="flex flex-col gap-1.5">
      <Label htmlFor={id}>{label}</Label>
      <Input id={id} className="h-11" maxLength={300} value={value} onChange={(e) => onChange(e.target.value)} {...props} />
    </div>
  )
}
