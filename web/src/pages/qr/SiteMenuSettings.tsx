import { useMutation, useQueryClient } from '@tanstack/react-query'
import { CheckCircle2, Download, Send, TriangleAlert } from 'lucide-react'
import { useState } from 'react'
import { toast } from 'sonner'
import { buttonVariants } from '@/components/ui/button'
import { Button } from '@/components/ui/button'
import { Card } from '@/components/ui/card'
import { Input } from '@/components/ui/input'
import { cn } from '@/lib/utils'
import { api } from '../../api/client'
import { formatDateTime } from '../../format'
import { siteMenuPage, useSiteMenuStatus, type SiteMenuStatus } from './siteMenu'

const DEFAULT_URL = 'https://pasaetlokantasi.com/menu/guncelle.php'

/** Web sitesindeki menünün programla eş gitmesi: dosyaları indir, siteye yükle, adresi kaydet. */
export function SiteMenuSettings() {
  const status = useSiteMenuStatus()
  if (!status.data) return null
  return <SiteMenuForm status={status.data} />
}

function SiteMenuForm({ status }: { status: SiteMenuStatus }) {
  const queryClient = useQueryClient()
  const [url, setUrl] = useState(status.url ?? DEFAULT_URL)
  const store = (s: SiteMenuStatus) => queryClient.setQueryData(['settings', 'site-menu'], s)

  const save = useMutation({
    mutationFn: () => api.put<SiteMenuStatus>('/settings/site-menu', { url }),
    onSuccess: (s) => {
      store(s)
      toast.success('Site adresi kaydedildi')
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

  return (
    <Card className="gap-4 p-4">
      <div>
        <h2 className="font-semibold">Web sitesindeki menü</h2>
        <p className="text-sm text-muted-foreground">
          Ürün adı, fiyat ve "tükendi" bilgisi siteye kendiliğinden gider (değişiklikten birkaç saniye sonra). Bilgisayar kapalıyken sitede son gönderilen menü kalır.
        </p>
      </div>

      <ol className="flex list-decimal flex-col gap-3 pl-5 text-sm">
        <li>
          Dosyaları indirin:
          <div className="mt-2 flex flex-wrap gap-2">
            <a
              href="/api/settings/site-menu/files/guncelle.php"
              download
              className={cn(buttonVariants({ variant: 'outline', size: 'sm' }))}
              onClick={() => setTimeout(() => void queryClient.invalidateQueries({ queryKey: ['settings', 'site-menu'] }), 1500)}
            >
              <Download /> guncelle.php
            </a>
            <a href="/api/settings/site-menu/files/menu.js" download className={cn(buttonVariants({ variant: 'outline', size: 'sm' }))}>
              <Download /> menu.js
            </a>
          </div>
          <p className="mt-1 text-xs text-muted-foreground">guncelle.php içinde gizli bir anahtar vardır; kimseyle paylaşmayın.</p>
        </li>
        <li>
          Hosting paneli (cPanel) → <b>Dosya Yöneticisi</b> → <code>public_html/menu</code> klasörüne ikisini de yükleyin. Eski <code>menu.js</code>'in üzerine yazılır (isterseniz
          önce adını <code>menu-eski.js</code> yapın).
        </li>
        <li>
          guncelle.php'nin adresini kaydedin:
          <div className="mt-2 flex flex-wrap gap-2">
            <Input aria-label="guncelle.php adresi" className="h-10 min-w-0 flex-1" value={url} onChange={(e) => setUrl(e.target.value)} />
            <Button className="h-10" disabled={save.isPending || !status.hasKey} onClick={() => save.mutate()}>
              Kaydet
            </Button>
          </div>
          {!status.hasKey && <p className="mt-1 text-xs text-muted-foreground">Önce guncelle.php'yi indirin (anahtar o anda oluşur).</p>}
        </li>
      </ol>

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
