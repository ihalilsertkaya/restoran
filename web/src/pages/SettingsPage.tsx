import { useMutation, useQueryClient } from '@tanstack/react-query'
import { ChevronRight, Plus, Printer } from 'lucide-react'
import { useState, type ChangeEvent, type FormEvent, type ReactNode } from 'react'
import { toast } from 'sonner'
import { DialogActions, ResponsiveDialog } from '@/components/ResponsiveDialog'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { Card } from '@/components/ui/card'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'
import { Switch } from '@/components/ui/switch'
import { Tabs, TabsContent, TabsList, TabsTrigger } from '@/components/ui/tabs'
import { ToggleGroup, ToggleGroupItem } from '@/components/ui/toggle-group'
import { api } from '../api/client'
import { keys, usePrintSettings, useUsers } from '../api/queries'
import type { ManagedUser, PrintSettings, UserRole } from '../api/types'
import { ROLE_LABELS } from '../auth-context'
import KitchenModeCard from './settings/KitchenModeCard'
import MailSection from './settings/MailSection'
import NotesSection from './settings/NotesSection'
import SystemSection from './settings/SystemSection'
import { NetworkScanCard, PrinterActions, type Target } from './settings/PrinterTools'
import TrendyolSection from './settings/TrendyolSection'

export default function SettingsPage() {
  return (
    <Tabs defaultValue="printer" className="mx-auto max-w-2xl gap-4">
      <TabsList className="grid h-11 w-full grid-cols-6">
        <TabsTrigger value="printer" className="text-base">
          Yazıcı
        </TabsTrigger>
        <TabsTrigger value="notes" className="text-sm sm:text-base">
          Notlar
        </TabsTrigger>
        <TabsTrigger value="trendyol" className="text-sm sm:text-base">
          Trendyol
        </TabsTrigger>
        <TabsTrigger value="mail" className="text-base">
          E-posta
        </TabsTrigger>
        <TabsTrigger value="system" className="text-base">
          Sistem
        </TabsTrigger>
        <TabsTrigger value="users" className="text-base">
          Kullanıcılar
        </TabsTrigger>
      </TabsList>
      <TabsContent value="printer">
        <PrinterSection />
      </TabsContent>
      <TabsContent value="notes">
        <NotesSection />
      </TabsContent>
      <TabsContent value="trendyol">
        <TrendyolSection />
      </TabsContent>
      <TabsContent value="mail">
        <MailSection />
      </TabsContent>
      <TabsContent value="system">
        <SystemSection />
      </TabsContent>
      <TabsContent value="users">
        <UsersSection />
      </TabsContent>
    </Tabs>
  )
}

/* ------------------------------------------------------------------ Yazıcı */

function PrinterSection() {
  const settings = usePrintSettings()
  return (
    <div className="flex flex-col gap-4">
      <KitchenModeCard />
      {settings.data && <PrinterForm initial={settings.data} />}
    </div>
  )
}

function PrinterForm({ initial }: { initial: PrintSettings }) {
  const queryClient = useQueryClient()
  const [form, setForm] = useState({
    receiptHost: initial.receiptHost ?? '',
    receiptPort: String(initial.receiptPort),
    kitchenHost: initial.kitchenHost ?? '',
    kitchenPort: String(initial.kitchenPort),
    paperWidth: initial.paperWidth,
    restaurantName: initial.restaurantName ?? '',
    receiptFooter: initial.receiptFooter ?? '',
    receiptSignature: initial.receiptSignature ?? '',
  })
  const field = (name: keyof typeof form): InputBinding => ({
    value: String(form[name]),
    onChange: (e) => setForm((f) => ({ ...f, [name]: e.target.value })),
  })

  const save = useMutation({
    // `values` verilirse (ör. taramada "Fiş yazıcısı yap") ekrandaki form yerine o kaydedilir.
    mutationFn: (values: typeof form | void) => {
      const v = values ?? form
      return api.put<PrintSettings>('/settings/printing', {
        ...v,
        receiptPort: Number(v.receiptPort) || 9100,
        kitchenPort: Number(v.kitchenPort) || 9100,
      })
    },
    onSuccess: (saved) => queryClient.setQueryData(keys.printer, saved),
  })
  // Test her zaman ekrandaki son ayarla yapılsın diye önce kaydedilir.
  const test = useMutation({
    mutationFn: async (target: Target) => {
      await save.mutateAsync()
      await api.post(`/settings/printing/test?target=${target}`)
    },
    onSuccess: () => toast.success('Test fişi gönderildi. Yazıcıdan çıktığını kontrol edin.'),
  })

  function applyFound(target: Target, host: string, port: number) {
    const next =
      target === 'Receipt'
        ? { ...form, receiptHost: host, receiptPort: String(port) }
        : { ...form, kitchenHost: host, kitchenPort: String(port) }
    setForm(next)
    save.mutate(next, {
      onSuccess: () => toast.success(`${target === 'Receipt' ? 'Fiş' : 'Mutfak'} yazıcısı ${host}:${port} olarak kaydedildi`),
    })
  }

  function submit(e: FormEvent) {
    e.preventDefault()
    save.mutate(undefined, { onSuccess: () => toast.success('Yazıcı ayarları kaydedildi') })
  }

  return (
    <form className="flex flex-col gap-4" onSubmit={submit}>
      <PrinterCard
        id="receipt"
        title="Fiş yazıcısı"
        description="Hesap fişi buradan çıkar. Tek yazıcınız varsa sadece bunu doldurun."
        host={field('receiptHost')}
        port={field('receiptPort')}
        onTest={() => test.mutate('Receipt')}
        testing={test.isPending && test.variables === 'Receipt'}
        canTest={!!form.receiptHost}
      >
        <PrinterActions target="Receipt" enabled={!!form.receiptHost} beforeAction={() => save.mutateAsync()} />
      </PrinterCard>
      <PrinterCard
        id="kitchen"
        title="Mutfak yazıcısı (isteğe bağlı)"
        description="Boş bırakılırsa mutfak fişleri de fiş yazıcısından çıkar."
        host={field('kitchenHost')}
        port={field('kitchenPort')}
        onTest={() => test.mutate('Kitchen')}
        testing={test.isPending && test.variables === 'Kitchen'}
        canTest={!!form.kitchenHost || !!form.receiptHost}
      >
        <PrinterActions target="Kitchen" enabled={!!form.kitchenHost || !!form.receiptHost} beforeAction={() => save.mutateAsync()} />
      </PrinterCard>

      <NetworkScanCard onUse={applyFound} />

      <Card className="gap-4 p-5">
        <h2 className="font-semibold">Fiş görünümü</h2>
        <div className="flex flex-col gap-1.5">
          <Label htmlFor="restaurant-name">Fişin başındaki ad</Label>
          <Input id="restaurant-name" className="h-12 text-base" placeholder="Ör. Lezzet Lokantası" {...field('restaurantName')} />
        </div>
        <div className="flex flex-col gap-1.5">
          <Label htmlFor="receipt-footer">Alt not</Label>
          <Input id="receipt-footer" className="h-12 text-base" placeholder="Ör. Afiyet olsun! · 0532 000 00 00" {...field('receiptFooter')} />
        </div>
        <div className="flex flex-col gap-1.5">
          <Label htmlFor="receipt-signature">Fiş altı imza</Label>
          <Input
            id="receipt-signature"
            className="h-12 text-base"
            maxLength={80}
            placeholder="Ör. Yazılım: X Yazılım Çözümleri · 0532 000 00 00"
            {...field('receiptSignature')}
          />
          <p className="text-xs text-muted-foreground">
            Sadece hesap fişinin en altına, küçük yazıyla basılır. Boş bırakılırsa basılmaz.
          </p>
        </div>
        <div className="flex flex-col gap-1.5">
          <Label>Kağıt genişliği</Label>
          <ToggleGroup
            type="single"
            variant="outline"
            spacing={2}
            value={String(form.paperWidth)}
            onValueChange={(v) => v && setForm((f) => ({ ...f, paperWidth: Number(v) as 58 | 80 }))}
            className="grid w-full grid-cols-2"
          >
            {['80', '58'].map((w) => (
              <ToggleGroupItem
                key={w}
                value={w}
                className="h-12 rounded-lg data-[state=on]:border-primary data-[state=on]:bg-primary data-[state=on]:text-primary-foreground"
              >
                {w} mm
              </ToggleGroupItem>
            ))}
          </ToggleGroup>
        </div>
      </Card>

      <Button className="h-12 text-base" disabled={save.isPending}>
        Kaydet
      </Button>

      <div className="rounded-xl bg-muted p-4 text-sm text-muted-foreground">
        <p className="mb-1 font-medium text-foreground">Yazıcının IP adresini bulmak için</p>
        Yukarıdaki <b>Ağda yazıcı bul</b> ile tarayın ya da yazıcı kapalıyken <b>FEED</b> tuşuna basılı tutup açın; yazdırdığı sayfada IP adresi yazar. Port genelde <b>9100</b>'dür.
        Yazıcıya modemden sabit IP verilirse adres değişmez.
      </div>
    </form>
  )
}

function PrinterCard({
  id,
  title,
  description,
  host,
  port,
  onTest,
  testing,
  canTest,
  children,
}: {
  id: string
  title: string
  description: string
  host: InputBinding
  port: InputBinding
  onTest: () => void
  testing: boolean
  canTest: boolean
  children?: ReactNode
}) {
  return (
    <Card className="gap-4 p-5">
      <div className="flex items-center gap-3">
        <span className="flex size-10 shrink-0 items-center justify-center rounded-full bg-primary/10 text-primary">
          <Printer className="size-5" />
        </span>
        <div>
          <h2 className="font-semibold">{title}</h2>
          <p className="text-sm text-muted-foreground">{description}</p>
        </div>
      </div>
      <div className="grid grid-cols-[1fr_6rem] gap-3">
        <div className="flex flex-col gap-1.5">
          <Label htmlFor={`${id}-host`}>IP adresi</Label>
          <Input id={`${id}-host`} className="h-12 text-base" inputMode="decimal" placeholder="192.168.1.100" {...host} />
        </div>
        <div className="flex flex-col gap-1.5">
          <Label htmlFor={`${id}-port`}>Port</Label>
          <Input id={`${id}-port`} className="h-12 text-base" inputMode="numeric" {...port} />
        </div>
      </div>
      <Button type="button" variant="outline" className="h-11" onClick={onTest} disabled={!canTest || testing}>
        {testing ? 'Gönderiliyor…' : 'Test fişi yazdır'}
      </Button>
      {children}
    </Card>
  )
}

/** Bir input'a bağlanan value + onChange çifti. */
type InputBinding = { value: string; onChange: (e: ChangeEvent<HTMLInputElement>) => void }

/* ------------------------------------------------------------------ Kullanıcılar */

function UsersSection() {
  const users = useUsers()
  const [editing, setEditing] = useState<ManagedUser | 'new' | null>(null)

  return (
    <div className="flex flex-col gap-3">
      <Button className="h-11 self-end px-4" onClick={() => setEditing('new')}>
        <Plus /> Kullanıcı ekle
      </Button>
      <Card className="gap-0 divide-y overflow-hidden py-0">
        {users.data?.map((u) => (
          <button key={u.id} onClick={() => setEditing(u)} className="flex items-center gap-3 px-4 py-3 text-left hover:bg-muted/50">
            <div className="flex-1">
              <p className="font-medium">{u.name}</p>
              <p className="text-sm text-muted-foreground">{ROLE_LABELS[u.role]}</p>
            </div>
            {!u.isActive && <Badge variant="secondary">Pasif</Badge>}
            <ChevronRight className="size-4 text-muted-foreground" />
          </button>
        ))}
      </Card>
      <p className="px-1 text-sm text-muted-foreground">
        <b>Garson:</b> sipariş ve ödeme alır. <b>Kasa:</b> + indirim, ikram, borca yazma, finans, gün sonu. <b>Yönetici:</b> her şey.
      </p>

      <ResponsiveDialog open={editing !== null} onOpenChange={(o) => !o && setEditing(null)} title={editing === 'new' ? 'Yeni kullanıcı' : 'Kullanıcıyı düzenle'}>
        {editing && <UserForm user={editing === 'new' ? null : editing} onClose={() => setEditing(null)} />}
      </ResponsiveDialog>
    </div>
  )
}

function UserForm({ user, onClose }: { user: ManagedUser | null; onClose: () => void }) {
  const queryClient = useQueryClient()
  const [name, setName] = useState(user?.name ?? '')
  const [role, setRole] = useState<UserRole>(user?.role ?? 'Waiter')
  const [pin, setPin] = useState('')
  const [isActive, setIsActive] = useState(user?.isActive ?? true)

  const save = useMutation({
    mutationFn: () => {
      const body = { name, role, pin: pin || null, isActive }
      return user ? api.put(`/users/${user.id}`, body) : api.post('/users', body)
    },
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: keys.users })
      toast.success('Kullanıcı kaydedildi')
      onClose()
    },
  })

  function submit(e: FormEvent) {
    e.preventDefault()
    save.mutate()
  }

  return (
    <form className="flex flex-col gap-4" onSubmit={submit}>
      <div className="flex flex-col gap-1.5">
        <Label htmlFor="user-name">Ad</Label>
        <Input id="user-name" className="h-12 text-base" value={name} onChange={(e) => setName(e.target.value)} required />
      </div>

      <div className="flex flex-col gap-1.5">
        <Label>Rol</Label>
        <ToggleGroup type="single" variant="outline" spacing={2} value={role} onValueChange={(v) => v && setRole(v as UserRole)} className="grid w-full grid-cols-3">
          {(['Waiter', 'Cashier', 'Admin'] as const).map((r) => (
            <ToggleGroupItem
              key={r}
              value={r}
              className="h-12 rounded-lg data-[state=on]:border-primary data-[state=on]:bg-primary data-[state=on]:text-primary-foreground"
            >
              {ROLE_LABELS[r]}
            </ToggleGroupItem>
          ))}
        </ToggleGroup>
      </div>

      <div className="flex flex-col gap-1.5">
        <Label htmlFor="user-pin">{user ? 'Yeni PIN (değişmeyecekse boş bırakın)' : 'PIN (4-6 rakam)'}</Label>
        <Input
          id="user-pin"
          className="h-12 text-base tracking-widest"
          inputMode="numeric"
          type="password"
          pattern="\d{4,6}"
          value={pin}
          onChange={(e) => setPin(e.target.value.replace(/\D/g, '').slice(0, 6))}
          required={!user}
        />
      </div>

      {user && (
        <label className="flex items-center justify-between rounded-xl border px-4 py-3">
          <span>
            <span className="block font-medium">Aktif</span>
            <span className="text-sm text-muted-foreground">Pasif kullanıcı giriş yapamaz.</span>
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
