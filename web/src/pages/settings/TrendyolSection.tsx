import { useMutation, useQueryClient } from '@tanstack/react-query'
import { ShoppingBag } from 'lucide-react'
import { useState, type ChangeEvent, type FormEvent } from 'react'
import { toast } from 'sonner'
import { Button } from '@/components/ui/button'
import { Card } from '@/components/ui/card'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'
import { Switch } from '@/components/ui/switch'
import { api } from '../../api/client'
import { keys, useTrendyolSettings } from '../../api/queries'
import type { TrendyolSettings, TrendyolStore } from '../../api/types'

export default function TrendyolSection() {
  const settings = useTrendyolSettings()
  if (!settings.data) return null
  return <TrendyolForm initial={settings.data} />
}

type InputBinding = { value: string; onChange: (e: ChangeEvent<HTMLInputElement>) => void }

function TrendyolForm({ initial }: { initial: TrendyolSettings }) {
  const queryClient = useQueryClient()
  const [form, setForm] = useState({
    enabled: initial.enabled,
    supplierId: initial.supplierId ? String(initial.supplierId) : '',
    apiKey: initial.apiKey ?? '',
    apiSecret: '',
    storeId: initial.storeId,
    agentEmail: initial.agentEmail ?? '',
    useStage: initial.useStage,
    autoAccept: initial.autoAccept,
    defaultPrepMinutes: String(initial.defaultPrepMinutes),
    syncMenu: initial.syncMenu,
  })
  const [stores, setStores] = useState<TrendyolStore[] | null>(null)
  const text = (name: 'supplierId' | 'apiKey' | 'apiSecret' | 'agentEmail' | 'defaultPrepMinutes'): InputBinding => ({
    value: form[name],
    onChange: (e) => setForm((f) => ({ ...f, [name]: e.target.value })),
  })

  const save = useMutation({
    mutationFn: (override?: Partial<typeof form>) => {
      const v = { ...form, ...override }
      return api.put<TrendyolSettings>('/settings/trendyol', {
        ...v,
        supplierId: Number(v.supplierId) || null,
        apiSecret: v.apiSecret || null,
        defaultPrepMinutes: Number(v.defaultPrepMinutes) || 25,
      })
    },
    onSuccess: (saved) => {
      queryClient.setQueryData(keys.trendyolSettings, saved)
      queryClient.invalidateQueries({ queryKey: keys.trendyol })
      setForm((f) => ({ ...f, apiSecret: '' }))
    },
  })
  // "Bağlantıyı dene" her zaman ekrandaki son bilgilerle çalışsın diye önce kaydeder.
  const test = useMutation({
    mutationFn: async () => {
      await save.mutateAsync(undefined)
      return api.post<TrendyolStore[]>('/settings/trendyol/test')
    },
    onSuccess: (list) => {
      setStores(list)
      toast.success(list.length ? `Bağlantı başarılı: ${list.length} restoran bulundu` : 'Bağlantı başarılı ama restoran bulunamadı')
    },
  })

  function submit(e: FormEvent) {
    e.preventDefault()
    save.mutate(undefined, { onSuccess: () => toast.success('Trendyol ayarları kaydedildi') })
  }

  return (
    <form className="flex flex-col gap-4" onSubmit={submit}>
      <Card className="gap-4 p-5">
        <div className="flex items-center gap-3">
          <span className="flex size-10 shrink-0 items-center justify-center rounded-full bg-primary/10 text-primary">
            <ShoppingBag className="size-5" />
          </span>
          <div className="flex-1">
            <h2 className="font-semibold">Trendyol Yemek (Uber Eats Trendyol Go)</h2>
            <p className="text-sm text-muted-foreground">Siparişler internetten çekilir; bilgisayara dışarıdan erişim gerekmez.</p>
          </div>
          <Switch checked={form.enabled} onCheckedChange={(v) => setForm((f) => ({ ...f, enabled: v }))} aria-label="Trendyol'u aç" />
        </div>

        <p className="rounded-lg bg-muted px-3 py-2 text-sm text-muted-foreground">
          Bilgiler Trendyol satıcı panelinde sağ üstte mağaza adınız → <b>Hesap Bilgilerim → Entegrasyon Bilgileri</b> sayfasındadır. Anahtarları kimseyle paylaşmayın.
        </p>

        <div className="grid gap-3 sm:grid-cols-2">
          <div className="flex flex-col gap-1.5">
            <Label htmlFor="ty-supplier">Satıcı numarası (supplierId)</Label>
            <Input id="ty-supplier" className="h-12 text-base" inputMode="numeric" autoComplete="off" {...text('supplierId')} />
          </div>
          <div className="flex flex-col gap-1.5">
            <Label htmlFor="ty-email">İşlemi yapan e-posta</Label>
            <Input id="ty-email" className="h-12 text-base" type="email" autoComplete="off" placeholder="restoran@ornek.com" {...text('agentEmail')} />
          </div>
          <div className="flex flex-col gap-1.5">
            <Label htmlFor="ty-key">API anahtarı (API KEY)</Label>
            <Input id="ty-key" className="h-12 text-base" autoComplete="off" {...text('apiKey')} />
          </div>
          <div className="flex flex-col gap-1.5">
            <Label htmlFor="ty-secret">Gizli anahtar (API SECRET)</Label>
            <Input
              id="ty-secret"
              className="h-12 text-base"
              type="password"
              autoComplete="new-password"
              placeholder={initial.hasApiSecret ? 'Kayıtlı. Değiştirmek için yeni anahtar yazın' : ''}
              {...text('apiSecret')}
            />
          </div>
        </div>

        <label className="flex items-center justify-between rounded-xl border px-4 py-3">
          <span>
            <span className="block font-medium">Test ortamı (stage)</span>
            <span className="text-sm text-muted-foreground">Sadece Trendyol'un verdiği test hesabıyla denerken açın. Canlıda kapalı olmalı.</span>
          </span>
          <Switch checked={form.useStage} onCheckedChange={(v) => setForm((f) => ({ ...f, useStage: v }))} />
        </label>

        <Button type="button" variant="outline" className="h-11" onClick={() => test.mutate()} disabled={test.isPending || !form.supplierId}>
          {test.isPending ? 'Deneniyor…' : 'Bağlantıyı dene ve restoranı seç'}
        </Button>

        {stores && (
          <div className="flex flex-col gap-2">
            <Label>Bu bilgisayarın siparişlerini alacağı restoran</Label>
            {stores.map((s) => (
              <Button
                key={s.id}
                type="button"
                variant={form.storeId === s.id ? 'default' : 'outline'}
                className="h-auto justify-start py-3 text-left"
                onClick={() => setForm((f) => ({ ...f, storeId: s.id }))}
              >
                <span className="flex flex-col">
                  <span className="font-medium">{s.name}</span>
                  <span className="text-xs opacity-80">
                    #{s.id} · {s.workingStatus === 'OPEN' ? 'açık' : 'kapalı'} · {s.deliveryType === 'STORE' ? 'kendi kurye' : 'Trendyol kuryesi'}
                  </span>
                </span>
              </Button>
            ))}
          </div>
        )}
        {!stores && form.storeId && <p className="text-sm text-muted-foreground">Seçili restoran numarası: #{form.storeId}</p>}
      </Card>

      <Card className="gap-4 p-5">
        <h2 className="font-semibold">Sipariş davranışı</h2>
        <label className="flex items-center justify-between rounded-xl border px-4 py-3">
          <span>
            <span className="block font-medium">Siparişleri otomatik kabul et</span>
            <span className="text-sm text-muted-foreground">Yeni sipariş gelince kasadaki kişi beklemeden kabul edilir ve mutfağa fiş basılır.</span>
          </span>
          <Switch checked={form.autoAccept} onCheckedChange={(v) => setForm((f) => ({ ...f, autoAccept: v }))} />
        </label>
        <div className="flex flex-col gap-1.5">
          <Label htmlFor="ty-prep">Varsayılan hazırlık süresi (dakika)</Label>
          <Input id="ty-prep" className="h-12 w-32 text-base" inputMode="numeric" {...text('defaultPrepMinutes')} />
        </div>
        <label className="flex items-center justify-between rounded-xl border px-4 py-3">
          <span>
            <span className="block font-medium">Menü "tükendi" durumunu otomatik eşitle</span>
            <span className="text-sm text-muted-foreground">Bizde tükendi olan, eşleştirilmiş ürün Trendyol'da da kapatılır (5 dakikada bir).</span>
          </span>
          <Switch checked={form.syncMenu} onCheckedChange={(v) => setForm((f) => ({ ...f, syncMenu: v }))} />
        </label>
      </Card>

      <Button className="h-12 text-base" disabled={save.isPending}>
        Kaydet
      </Button>
    </form>
  )
}
