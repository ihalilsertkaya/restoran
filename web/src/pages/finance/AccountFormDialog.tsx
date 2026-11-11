import { useMutation, useQueryClient } from '@tanstack/react-query'
import { useState, type FormEvent } from 'react'
import { DialogActions, ResponsiveDialog } from '@/components/ResponsiveDialog'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'
import { Switch } from '@/components/ui/switch'
import { api } from '../../api/client'
import type { AccountKind, AccountSummary } from '../../api/types'

interface Props {
  kind: AccountKind
  open: boolean
  onClose: () => void
  /** Düzenlenecek hesap; yoksa yeni hesap açılır. */
  account?: AccountSummary
  onSaved?: (id: number | null) => void
}

export function AccountFormDialog({ kind, open, onClose, account, onSaved }: Props) {
  const title = account ? 'Hesabı düzenle' : kind === 'Customer' ? 'Yeni müşteri' : 'Yeni tedarikçi'
  return (
    <ResponsiveDialog open={open} onOpenChange={(o) => !o && onClose()} title={title}>
      <AccountForm kind={kind} account={account} onClose={onClose} onSaved={onSaved} />
    </ResponsiveDialog>
  )
}

function AccountForm({ kind, account, onClose, onSaved }: Omit<Props, 'open'>) {
  const queryClient = useQueryClient()
  const [name, setName] = useState(account?.name ?? '')
  const [phone, setPhone] = useState(account?.phone ?? '')
  const [note, setNote] = useState(account?.note ?? '')
  const [isActive, setIsActive] = useState(account?.isActive ?? true)

  const save = useMutation({
    mutationFn: async () => {
      if (account) {
        await api.put(`/accounts/${account.id}`, { name, phone, note, isActive })
        return account.id
      }
      return (await api.post<AccountSummary>('/accounts', { kind, name, phone, note })).id
    },
    onSuccess: (id) => {
      queryClient.invalidateQueries({ queryKey: ['accounts'] })
      onSaved?.(account ? null : id)
      onClose()
    },
  })

  function submit(e: FormEvent) {
    e.preventDefault()
    save.mutate()
  }

  return (
    <form className="flex flex-col gap-4" onSubmit={submit}>
      <Field id="acc-name" label={kind === 'Customer' ? 'Müşteri adı' : 'Firma / kişi adı'}>
        <Input id="acc-name" className="h-12 text-base" value={name} onChange={(e) => setName(e.target.value)} required autoFocus />
      </Field>
      <Field id="acc-phone" label="Telefon (isteğe bağlı)">
        <Input id="acc-phone" className="h-12 text-base" inputMode="tel" value={phone} onChange={(e) => setPhone(e.target.value)} />
      </Field>
      <Field id="acc-note" label="Not (isteğe bağlı)">
        <Input
          id="acc-note"
          className="h-12 text-base"
          placeholder={kind === 'Supplier' ? 'Ör. et, sebze, içecek' : ''}
          value={note}
          onChange={(e) => setNote(e.target.value)}
        />
      </Field>
      {account && (
        <label className="flex items-center justify-between rounded-xl border px-4 py-3">
          <span>
            <span className="block font-medium">Aktif</span>
            <span className="text-sm text-muted-foreground">Pasif hesaplar listede görünmez, geçmişi silinmez.</span>
          </span>
          <Switch checked={isActive} onCheckedChange={setIsActive} />
        </label>
      )}
      <DialogActions>
        <Button type="button" variant="outline" className="h-12 text-base" onClick={onClose}>
          Vazgeç
        </Button>
        <Button className="h-12 text-base" disabled={save.isPending}>
          Kaydet
        </Button>
      </DialogActions>
    </form>
  )
}

function Field({ id, label, children }: { id: string; label: string; children: React.ReactNode }) {
  return (
    <div className="flex flex-col gap-1.5">
      <Label htmlFor={id}>{label}</Label>
      {children}
    </div>
  )
}
