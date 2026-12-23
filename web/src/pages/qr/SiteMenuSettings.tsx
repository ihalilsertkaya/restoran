import { useMutation, useQueryClient } from '@tanstack/react-query'
import { CheckCircle2, Copy, Download, Eye, EyeOff, KeyRound, Send, TriangleAlert } from 'lucide-react'
import { useState } from 'react'
import { toast } from 'sonner'
import { ConfirmButton } from '@/components/ConfirmButton'
import { Button, buttonVariants } from '@/components/ui/button'
import { Card } from '@/components/ui/card'
import { Input } from '@/components/ui/input'
import { cn } from '@/lib/utils'
import { api } from '../../api/client'
import { formatDateTime } from '../../format'
import { siteMenuPage, useSiteMenuStatus, type SiteMenuStatus } from './siteMenu'

const FILES = [
  { name: 'guncelle.php', hint: 'Zorunlu. Programdan gelen menüyü alır, menu.json olarak kaydeder (anahtar içinde yazılıdır).' },
  { name: 'index.html', hint: 'Siteniz yoksa: hazır, telefona uygun menü sayfası.' },
  { name: 'menu.js', hint: 'Menü sayfanız "menuData" listesini menu.js dosyasından okuyorsa, o dosyanın yerine.' },
] as const

/** Web sitesindeki menünün programla eş gitmesi. Her restoran kendi hostingini ve anahtarını kullanır. */
export function SiteMenuSettings() {
  const status = useSiteMenuStatus()
  if (!status.data) return null
  return <SiteMenuForm status={status.data} />
}

function SiteMenuForm({ status }: { status: SiteMenuStatus }) {
  const queryClient = useQueryClient()
  const [url, setUrl] = useState(status.url ?? '')
  const [key, setKey] = useState<string | null>(null)
  const [showKey, setShowKey] = useState(false)
  const store = (s: SiteMenuStatus) => queryClient.setQueryData(['settings', 'site-menu'], s)
  const refresh = () => void queryClient.invalidateQueries({ queryKey: ['settings', 'site-menu'] })

  const save = useMutation({
    mutationFn: () => api.put<SiteMenuStatus>('/settings/site-menu', { url: url.trim() || null }),
    onSuccess: (s) => {
      store(s)
      toast.success(s.url ? 'Site adresi kaydedildi' : 'Site bağlantısı kapatıldı')
    },
  })
  const publish = useMutation({
    mutationFn: () => api.post<SiteMenuStatus>('/settings/site-menu/publish'),
    onSuccess: (s) => {
      store(s)
      if (s.lastError) toast.error(s.lastError)
      else toast.success('Menü siteye gönderildi')
    },
  })
  const loadKey = useMutation({
    mutationFn: () => api.get<{ key: string }>('/settings/site-menu/key'),
    onSuccess: (k) => {
      setKey(k.key)
      refresh()
    },
  })
  const renew = useMutation({
    mutationFn: () => api.post<SiteMenuStatus>('/settings/site-menu/renew-key'),
    onSuccess: (s) => {
      store(s)
      setKey(null)
      setShowKey(false)
      toast.success('Yeni anahtar oluşturuldu. guncelle.php dosyasını yeniden indirip siteye yükleyin.')
    },
  })

  async function copyKey() {
    const value = key ?? (await loadKey.mutateAsync()).key
    await navigator.clipboard.writeText(value)
    toast.success('Anahtar kopyalandı')
  }

  return (
    <Card className="gap-4 p-4">
      <div>
        <h2 className="font-semibold">Web sitesindeki menü</h2>
        <p className="text-sm text-muted-foreground">
          Ürün adı, fiyat ve "tükendi" bilgisi kendi hostinginizdeki menüye kendiliğinden gider (değişiklikten birkaç saniye sonra). PHP destekleyen her
          hosting olur. Bilgisayar kapalıyken sitede son gönderilen menü kalır.
        </p>
      </div>

      <ol className="flex list-decimal flex-col gap-4 pl-5 text-sm">
        <li>
          Dosyaları indirin:
          <ul className="mt-2 flex flex-col gap-2">
            {FILES.map((f) => (
              <li key={f.name} className="flex flex-wrap items-center gap-2">
                <a
                  href={`/api/settings/site-menu/files/${f.name}`}
                  download
                  className={cn(buttonVariants({ variant: 'outline', size: 'sm' }), 'w-36 justify-start')}
                  onClick={() => f.name === 'guncelle.php' && setTimeout(refresh, 1500)}
                >
                  <Download /> {f.name}
                </a>
                <span className="min-w-0 flex-1 text-xs text-muted-foreground">{f.hint}</span>
              </li>
            ))}
          </ul>
        </li>
        <li>
          Hosting panelinden (cPanel, Plesk…) dosya yöneticisiyle sitenizde bir klasöre yükleyin, ör. <code>public_html/menu</code>. Klasör PHP'nin yazabileceği
          olmalı (menu.json oraya yazılır).
        </li>
        <li>
          guncelle.php'nin adresini girin:
          <div className="mt-2 flex flex-wrap gap-2">
            <Input
              aria-label="guncelle.php adresi"
              className="h-10 min-w-0 flex-1"
              placeholder="https://siteniz.com/menu/guncelle.php"
              value={url}
              onChange={(e) => setUrl(e.target.value)}
            />
            <Button className="h-10" disabled={save.isPending} onClick={() => save.mutate()}>
              Kaydet
            </Button>
          </div>
        </li>
      </ol>

      <div className="flex flex-col gap-2 rounded-xl border p-3">
        <div className="flex items-center gap-2 text-sm font-medium">
          <KeyRound className="size-4 text-muted-foreground" /> Anahtar
        </div>
        <div className="flex flex-wrap items-center gap-2">
          <code className="min-w-0 flex-1 truncate rounded bg-muted px-2 py-1.5 text-xs">
            {showKey && key ? key : status.hasKey ? '•'.repeat(24) : 'Henüz oluşturulmadı (guncelle.php indirilince oluşur)'}
          </code>
          {status.hasKey && (
            <>
              <Button
                size="sm"
                variant="ghost"
                aria-label={showKey ? 'Anahtarı gizle' : 'Anahtarı göster'}
                onClick={() => {
                  if (!key) loadKey.mutate()
                  setShowKey(!showKey)
                }}
              >
                {showKey ? <EyeOff /> : <Eye />}
              </Button>
              <Button size="sm" variant="ghost" aria-label="Anahtarı kopyala" onClick={() => void copyKey()}>
                <Copy />
              </Button>
            </>
          )}
          <ConfirmButton size="sm" variant="outline" confirmLabel="Eski dosya çalışmaz, yenilensin mi?" disabled={renew.isPending} onConfirm={() => renew.mutate()}>
            Anahtarı yenile
          </ConfirmButton>
        </div>
        <p className="text-xs text-muted-foreground">
          Anahtar başkasının eline geçtiyse ya da site değiştiyse yenileyin; sonra guncelle.php'yi yeniden indirip siteye yükleyin. Anahtar guncelle.php'nin
          içinde <code>MENU_KEY</code> satırındadır, isterseniz elle de yapıştırabilirsiniz.
        </p>
      </div>

      {status.url && (
        <div className="flex flex-wrap items-center justify-between gap-3 rounded-xl border bg-muted/30 p-3 text-sm">
          {status.lastError ? (
            <span className="flex items-start gap-2 text-destructive">
              <TriangleAlert className="mt-0.5 size-4 shrink-0" /> {status.lastError}
            </span>
          ) : status.lastSync ? (
            <span className="flex items-center gap-2">
              <CheckCircle2 className="size-4 text-success" /> Son gönderim: {formatDateTime(status.lastSync)}
            </span>
          ) : (
            <span className="text-muted-foreground">Henüz gönderilmedi.</span>
          )}
          <div className="flex gap-2">
            <a href={siteMenuPage(status.url)!} target="_blank" rel="noreferrer" className={cn(buttonVariants({ variant: 'ghost', size: 'sm' }))}>
              Siteyi aç
            </a>
            <Button size="sm" disabled={publish.isPending} onClick={() => publish.mutate()}>
              <Send /> Şimdi gönder
            </Button>
          </div>
        </div>
      )}
    </Card>
  )
}
