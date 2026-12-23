import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { ExternalLink, Printer } from 'lucide-react'
import QRCode from 'qrcode'
import { useEffect, useState } from 'react'
import { toast } from 'sonner'
import { Button } from '@/components/ui/button'
import { Card } from '@/components/ui/card'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'
import { Switch } from '@/components/ui/switch'
import { api } from '../../api/client'
import { useTables } from '../../api/queries'
import { siteMenuPage, useSiteMenuStatus } from './siteMenu'

interface QrSettings {
  enabled: boolean
  baseUrl: string | null
  lanAddresses: string[]
}

const escapeHtml = (s: string) => s.replace(/[&<>"]/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' })[c]!)

/** QR menü ayarı, kod önizlemesi ve masa kartlarının yazdırılması. */
export function QrMenuSettings() {
  const settings = useQuery({ queryKey: ['settings', 'qr'], queryFn: () => api.get<QrSettings>('/settings/qr') })
  if (!settings.data) return null
  return <QrForm initial={settings.data} />
}

function QrForm({ initial }: { initial: QrSettings }) {
  const queryClient = useQueryClient()
  const tables = useTables()
  const [enabled, setEnabled] = useState(initial.enabled)
  const port = window.location.port ? `:${window.location.port}` : ''
  const site = useSiteMenuStatus()
  const sitePage = site.data?.lastSync ? siteMenuPage(site.data.url) : null
  const suggested = [
    ...(sitePage ? [{ label: 'Web sitesi', url: sitePage }] : []),
    ...initial.lanAddresses.map((ip) => ({ label: 'Restoran Wi-Fi', url: `${window.location.protocol}//${ip}${port}/qr` })),
  ]
  // Eski kayıtlarda sadece sunucu adresi tutuluyordu (sonuna /qr eklenirdi).
  const saved = initial.baseUrl && new URL(initial.baseUrl).pathname === '/' ? `${initial.baseUrl}/qr` : initial.baseUrl
  const [menuUrl, setMenuUrl] = useState(saved ?? suggested[0]?.url ?? `${window.location.origin}/qr`)
  const [svg, setSvg] = useState('')

  useEffect(() => {
    let cancelled = false
    void QRCode.toString(menuUrl, { type: 'svg', margin: 1, errorCorrectionLevel: 'M' }).then((s) => !cancelled && setSvg(s))
    return () => {
      cancelled = true
    }
  }, [menuUrl])

  const save = useMutation({
    mutationFn: () => api.put<QrSettings>('/settings/qr', { enabled, baseUrl: menuUrl }),
    onSuccess: (saved) => {
      queryClient.setQueryData(['settings', 'qr'], saved)
      toast.success('QR menü ayarı kaydedildi')
    },
  })

  async function printCards() {
    const list = tables.data?.length ? tables.data.map((t) => ({ title: t.name, url: `${menuUrl}?masa=${encodeURIComponent(t.name)}` })) : [{ title: 'Menü', url: menuUrl }]
    const cards = await Promise.all(list.map(async (c) => ({ ...c, svg: await QRCode.toString(c.url, { type: 'svg', margin: 1 }) })))
    const w = window.open('', '_blank')
    if (!w) return toast.error('Yazdırma penceresi açılamadı (açılır pencere engelli olabilir).')
    w.document.write(`<!doctype html><html lang="tr"><head><meta charset="utf-8"><title>QR menü kartları</title>
<style>body{font-family:system-ui,sans-serif;margin:0}.grid{display:grid;grid-template-columns:repeat(2,1fr);gap:8mm;padding:10mm}
.card{border:1px dashed #999;border-radius:4mm;padding:6mm;text-align:center;break-inside:avoid}.card svg{width:55mm;height:55mm}
h2{margin:0 0 2mm;font-size:16pt}p{margin:2mm 0 0;font-size:10pt;color:#444}</style></head><body><div class="grid">
${cards.map((c) => `<div class="card"><h2>${escapeHtml(c.title)}</h2>${c.svg}<p>Menüyü görmek için okutun</p></div>`).join('')}
</div><script>window.onload=()=>window.print()</script></body></html>`)
    w.document.close()
  }

  return (
    <Card className="gap-4 p-4">
      <div>
        <h2 className="font-semibold">QR menü</h2>
        <p className="text-sm text-muted-foreground">
          Müşteri masadaki QR kodu telefonuyla okutunca menüyü ve fiyatları görür. Telefonun restoranın Wi-Fi ağına bağlı olması gerekir.
        </p>
      </div>
      <label className="flex items-center justify-between rounded-xl border px-4 py-3">
        <span className="font-medium">{enabled ? 'Açık' : 'Kapalı'}</span>
        <Switch checked={enabled} onCheckedChange={setEnabled} />
      </label>
      <div className="flex flex-col gap-1.5">
        <Label htmlFor="qr-base">QR kodun açacağı adres</Label>
        <Input id="qr-base" className="h-11" value={menuUrl} onChange={(e) => setMenuUrl(e.target.value)} />
        {suggested.length > 0 && (
          <div className="flex flex-wrap gap-2">
            {suggested.map((s) => (
              <Button key={s.url} type="button" size="sm" variant={s.url === menuUrl ? 'default' : 'outline'} onClick={() => setMenuUrl(s.url)}>
                {s.label}: {s.url}
              </Button>
            ))}
          </div>
        )}
        <p className="text-xs text-muted-foreground">
          Web sitesi seçilirse müşterinin Wi-Fi'ye bağlanması gerekmez. Restoran Wi-Fi adresi için modemden bu bilgisayara sabit IP verilmesi önerilir.
        </p>
      </div>
      <div className="flex flex-wrap items-center gap-4">
        <div className="size-40 rounded-lg border bg-white p-2 [&_svg]:size-full" dangerouslySetInnerHTML={{ __html: svg }} />
        <div className="flex min-w-0 flex-1 flex-col gap-2">
          <a href={menuUrl} target="_blank" rel="noreferrer" className="flex items-center gap-1 text-sm break-all text-primary underline">
            {menuUrl} <ExternalLink className="size-3.5 shrink-0" />
          </a>
          <Button type="button" variant="outline" className="h-10 self-start" onClick={() => void printCards()}>
            <Printer /> Masa kartlarını yazdır
          </Button>
        </div>
      </div>
      <Button className="h-11 self-end" disabled={save.isPending} onClick={() => save.mutate()}>
        Kaydet
      </Button>
    </Card>
  )
}
