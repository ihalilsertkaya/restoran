import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Mail } from 'lucide-react'
import { useState, type ChangeEvent, type FormEvent } from 'react'
import { toast } from 'sonner'
import { Button } from '@/components/ui/button'
import { Card } from '@/components/ui/card'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'
import { Switch } from '@/components/ui/switch'
import { api } from '../../api/client'
import { keys, useMailSettings } from '../../api/queries'
import type { MailSettings, ReportKind } from '../../api/types'

export default function MailSection() {
  const settings = useMailSettings()
  if (!settings.data) return null
  return <MailForm initial={settings.data} />
}

type InputBinding = { value: string; onChange: (e: ChangeEvent<HTMLInputElement>) => void }

const REPORTS: { kind: ReportKind; label: string; hint: string; enabled: 'dailyEnabled' | 'weeklyEnabled' | 'monthlyEnabled'; time: 'dailyTime' | 'weeklyTime' | 'monthlyTime' }[] = [
  { kind: 'Daily', label: 'Günlük rapor', hint: '12:00 ve sonrası: o günün raporu. Sabah saati: dünün raporu.', enabled: 'dailyEnabled', time: 'dailyTime' },
  { kind: 'Weekly', label: 'Haftalık rapor', hint: 'Her pazartesi, geçen haftanın (pazartesi-pazar) raporu.', enabled: 'weeklyEnabled', time: 'weeklyTime' },
  { kind: 'Monthly', label: 'Aylık rapor', hint: 'Her ayın 1\'i, geçen ayın raporu.', enabled: 'monthlyEnabled', time: 'monthlyTime' },
]

function MailForm({ initial }: { initial: MailSettings }) {
  const queryClient = useQueryClient()
  const [form, setForm] = useState({
    host: initial.host ?? '',
    port: String(initial.port),
    user: initial.user ?? '',
    password: '',
    fromAddress: initial.fromAddress ?? '',
    fromName: initial.fromName ?? '',
    recipients: initial.recipients ?? '',
    dailyEnabled: initial.dailyEnabled,
    dailyTime: initial.dailyTime,
    weeklyEnabled: initial.weeklyEnabled,
    weeklyTime: initial.weeklyTime,
    monthlyEnabled: initial.monthlyEnabled,
    monthlyTime: initial.monthlyTime,
  })
  const text = (name: 'host' | 'port' | 'user' | 'password' | 'fromAddress' | 'fromName' | 'recipients' | 'dailyTime' | 'weeklyTime' | 'monthlyTime'): InputBinding => ({
    value: form[name],
    onChange: (e) => setForm((f) => ({ ...f, [name]: e.target.value })),
  })

  const save = useMutation({
    mutationFn: () => api.put<MailSettings>('/settings/mail', { ...form, port: Number(form.port) || 587, password: form.password || null }),
    onSuccess: (saved) => {
      queryClient.setQueryData(keys.mail, saved)
      queryClient.invalidateQueries({ queryKey: keys.systemStatus })
      setForm((f) => ({ ...f, password: '' }))
    },
  })
  // Test ve "şimdi gönder" her zaman ekrandaki son ayarla yapılsın diye önce kaydedilir.
  const test = useMutation({
    mutationFn: async () => {
      await save.mutateAsync()
      await api.post('/settings/mail/test')
    },
    onSuccess: () => toast.success('Test e-postası gönderildi. Gelen kutunuzu (ve spam klasörünü) kontrol edin.'),
  })
  const sendNow = useMutation({
    mutationFn: async (kind: ReportKind) => {
      await save.mutateAsync()
      await api.post(`/settings/mail/send-report?kind=${kind}`)
    },
    onSuccess: () => toast.success('Rapor e-postası gönderildi.'),
  })

  function submit(e: FormEvent) {
    e.preventDefault()
    save.mutate(undefined, { onSuccess: () => toast.success('E-posta ayarları kaydedildi') })
  }

  const hasPassword = initial.hasPassword

  return (
    <form className="flex flex-col gap-4" onSubmit={submit}>
      <Card className="gap-4 p-5">
        <div className="flex items-center gap-3">
          <span className="flex size-10 shrink-0 items-center justify-center rounded-full bg-primary/10 text-primary">
            <Mail className="size-5" />
          </span>
          <div>
            <h2 className="font-semibold">E-posta sunucusu (SMTP)</h2>
            <p className="text-sm text-muted-foreground">Raporları gönderecek posta hesabı. Sadece bu iş için ayrı bir hesap açmanız önerilir.</p>
          </div>
        </div>
        <div className="grid grid-cols-[1fr_6rem] gap-3">
          <div className="flex flex-col gap-1.5">
            <Label htmlFor="mail-host">Sunucu</Label>
            <Input id="mail-host" className="h-12 text-base" placeholder="smtp.gmail.com" autoComplete="off" {...text('host')} />
          </div>
          <div className="flex flex-col gap-1.5">
            <Label htmlFor="mail-port">Port</Label>
            <Input id="mail-port" className="h-12 text-base" inputMode="numeric" {...text('port')} />
          </div>
        </div>
        <div className="flex flex-col gap-1.5">
          <Label htmlFor="mail-user">Kullanıcı adı</Label>
          <Input id="mail-user" className="h-12 text-base" placeholder="rapor@ornek.com" autoComplete="off" {...text('user')} />
        </div>
        <div className="flex flex-col gap-1.5">
          <Label htmlFor="mail-password">Şifre</Label>
          <Input
            id="mail-password"
            className="h-12 text-base"
            type="password"
            autoComplete="new-password"
            placeholder={hasPassword ? 'Kayıtlı. Değiştirmek için yeni şifre yazın' : ''}
            {...text('password')}
          />
          <p className="text-xs text-muted-foreground">
            Port 587 (STARTTLS) veya 465 (SSL) otomatik tanınır. Gmail için normal şifre değil “uygulama şifresi” gerekir.
          </p>
        </div>
        <div className="grid gap-3 sm:grid-cols-2">
          <div className="flex flex-col gap-1.5">
            <Label htmlFor="mail-from">Gönderen adresi (boşsa kullanıcı adı)</Label>
            <Input id="mail-from" className="h-12 text-base" {...text('fromAddress')} />
          </div>
          <div className="flex flex-col gap-1.5">
            <Label htmlFor="mail-from-name">Gönderen adı</Label>
            <Input id="mail-from-name" className="h-12 text-base" placeholder="Lezzet Lokantası" {...text('fromName')} />
          </div>
        </div>
        <div className="flex flex-col gap-1.5">
          <Label htmlFor="mail-recipients">Alıcılar</Label>
          <Input id="mail-recipients" className="h-12 text-base" placeholder="sahip@ornek.com, muhasebe@ornek.com" {...text('recipients')} />
          <p className="text-xs text-muted-foreground">Birden fazla adresi virgülle ayırın.</p>
        </div>
        <Button type="button" variant="outline" className="h-11" onClick={() => test.mutate()} disabled={test.isPending || !form.host}>
          {test.isPending ? 'Gönderiliyor…' : 'Test e-postası gönder'}
        </Button>
      </Card>

      <Card className="gap-4 p-5">
        <h2 className="font-semibold">Otomatik raporlar</h2>
        {REPORTS.map((r) => (
          <div key={r.kind} className="flex flex-col gap-2 rounded-xl border p-3">
            <div className="flex items-center gap-3">
              <Switch checked={form[r.enabled]} onCheckedChange={(v) => setForm((f) => ({ ...f, [r.enabled]: v }))} aria-label={r.label} />
              <span className="flex-1 font-medium">{r.label}</span>
              <Input type="time" className="h-11 w-32 text-base" {...text(r.time)} />
            </div>
            <p className="text-xs text-muted-foreground">{r.hint}</p>
            <Button
              type="button"
              variant="ghost"
              className="h-9 self-start px-2 text-sm"
              disabled={sendNow.isPending || !form.host}
              onClick={() => sendNow.mutate(r.kind)}
            >
              {sendNow.isPending && sendNow.variables === r.kind ? 'Gönderiliyor…' : 'Şimdi bir tane gönder'}
            </Button>
          </div>
        ))}
        <p className="text-xs text-muted-foreground">
          Bilgisayar gönderim saatinde kapalıysa veya internet yoksa, açılınca / bağlanınca kaçırılan rapor gönderilir. Aynı rapor iki kez gitmez.
        </p>
      </Card>

      <Button className="h-12 text-base" disabled={save.isPending}>
        Kaydet
      </Button>
    </form>
  )
}
