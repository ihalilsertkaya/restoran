import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Activity, Network, Printer, Radar, Scissors, Vault } from 'lucide-react'
import { useEffect, useState, type ChangeEvent, type FormEvent } from 'react'
import { toast } from 'sonner'
import { DialogActions, ResponsiveDialog } from '@/components/ResponsiveDialog'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { Card } from '@/components/ui/card'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'
import { Switch } from '@/components/ui/switch'
import { api } from '../../api/client'
import { keys } from '../../api/queries'
import type { PrintSettings, PrinterNetworkConfig, PrinterStatusInfo, ScanResult, ScannedDevice } from '../../api/types'

export type Target = 'Receipt' | 'Kitchen'

/* ------------------------------------------------------------ Durum / çekmece / kes / ağ */

/**
 * Yazıcı kartının altındaki araçlar. `beforeAction` ekrandaki son ayarı kaydeder; böylece
 * kullanıcı IP'yi yazıp Kaydet'e basmadan da deneyebilir.
 */
export function PrinterActions({
  target,
  enabled,
  beforeAction,
}: {
  target: Target
  enabled: boolean
  beforeAction: () => Promise<unknown>
}) {
  const [status, setStatus] = useState<PrinterStatusInfo | null>(null)
  const [networkOpen, setNetworkOpen] = useState(false)

  const check = useMutation({
    mutationFn: async () => {
      await beforeAction()
      return api.get<PrinterStatusInfo>(`/settings/printing/status?target=${target}`)
    },
    onSuccess: setStatus,
    onError: () => setStatus(null),
  })
  const command = useMutation({
    mutationFn: async (kind: 'drawer' | 'cut') => {
      await beforeAction()
      await api.post(`/settings/printing/${kind}?target=${target}`)
      return kind
    },
    onSuccess: (kind) => toast.success(kind === 'drawer' ? 'Çekmece açma komutu gönderildi' : 'Kağıt kesildi'),
  })

  const healthy = status && status.online && !status.paperEnd && !status.coverOpen && !status.cutterError && !status.otherError

  return (
    <div className="flex flex-col gap-3">
      <div className="grid grid-cols-2 gap-2 sm:grid-cols-4">
        <Button type="button" variant="outline" className="h-11" disabled={!enabled || check.isPending} onClick={() => check.mutate()}>
          <Activity /> {check.isPending ? 'Bakılıyor…' : 'Durum'}
        </Button>
        <Button
          type="button"
          variant="outline"
          className="h-11"
          disabled={!enabled || command.isPending}
          onClick={() => command.mutate('drawer')}
        >
          <Vault /> Çekmece aç
        </Button>
        <Button type="button" variant="outline" className="h-11" disabled={!enabled || command.isPending} onClick={() => command.mutate('cut')}>
          <Scissors /> Kağıt kes
        </Button>
        <Button
          type="button"
          variant="outline"
          className="h-11"
          disabled={!enabled}
          onClick={async () => {
            await beforeAction()
            setNetworkOpen(true)
          }}
        >
          <Network /> Ağ ayarları
        </Button>
      </div>
      {status && (
        <div className="flex flex-wrap items-center gap-2 text-sm">
          <Badge variant={healthy ? 'default' : 'destructive'}>{status.summary}</Badge>
          {status.paperNearEnd && !status.paperEnd && <Badge variant="secondary">Kağıt azaldı</Badge>}
          {!status.online && <Badge variant="secondary">Çevrimdışı</Badge>}
        </div>
      )}
      {networkOpen && <NetworkDialog target={target} onClose={() => setNetworkOpen(false)} />}
    </div>
  )
}

function NetworkDialog({ target, onClose }: { target: Target; onClose: () => void }) {
  const queryClient = useQueryClient()
  const [form, setForm] = useState<PrinterNetworkConfig | null>(null)
  const [confirming, setConfirming] = useState(false)

  const load = useMutation({
    mutationFn: () => api.get<PrinterNetworkConfig>(`/settings/printing/network?target=${target}`),
    onSuccess: setForm,
    onError: onClose,
  })
  const save = useMutation({
    mutationFn: (config: PrinterNetworkConfig) => api.put<PrintSettings>(`/settings/printing/network?target=${target}`, config),
    onSuccess: (saved) => {
      queryClient.setQueryData(keys.printer, saved)
      toast.success('Ayar yazıcıya gönderildi. Yazıcı yeniden başlıyor; yaklaşık 20 saniye sonra hazır olur.')
      onClose()
    },
  })

  // Açılınca bir kez oku.
  const { mutate: read } = load
  useEffect(() => read(), [read])

  function submit(e: FormEvent) {
    e.preventDefault()
    if (!confirming) {
      setConfirming(true)
      return
    }
    if (form) save.mutate(form)
  }

  const set = (name: 'ip' | 'mask' | 'gateway') => ({
    value: form?.[name] ?? '',
    onChange: (e: ChangeEvent<HTMLInputElement>) => {
      setConfirming(false)
      setForm((f) => (f ? { ...f, [name]: e.target.value } : f))
    },
  })

  return (
    <ResponsiveDialog
      open
      onOpenChange={(open) => !open && onClose()}
      title="Yazıcı ağ ayarları"
      description="Xprinter ağ kartları içindir. Kaydedince yazıcı yeniden başlar."
    >
      {!form ? (
        <p className="py-6 text-center text-sm text-muted-foreground">Yazıcıdan okunuyor…</p>
      ) : (
        <form className="flex flex-col gap-4" onSubmit={submit}>
          {form.mac && <p className="text-sm text-muted-foreground">MAC adresi: {form.mac}</p>}
          <div className="flex items-center justify-between gap-3 rounded-lg border p-3">
            <div>
              <Label htmlFor="net-dhcp">Otomatik IP (DHCP)</Label>
              <p className="text-xs text-muted-foreground">Kapalı tutun: IP sabit kalır, fişler hep aynı adrese gider.</p>
            </div>
            <Switch
              id="net-dhcp"
              checked={form.dhcp}
              onCheckedChange={(dhcp) => {
                setConfirming(false)
                setForm((f) => (f ? { ...f, dhcp } : f))
              }}
            />
          </div>
          {!form.dhcp && (
            <>
              <div className="flex flex-col gap-1.5">
                <Label htmlFor="net-ip">IP adresi</Label>
                <Input id="net-ip" className="h-12 text-base" inputMode="decimal" {...set('ip')} />
              </div>
              <div className="grid grid-cols-2 gap-3">
                <div className="flex flex-col gap-1.5">
                  <Label htmlFor="net-mask">Alt ağ maskesi</Label>
                  <Input id="net-mask" className="h-12 text-base" inputMode="decimal" {...set('mask')} />
                </div>
                <div className="flex flex-col gap-1.5">
                  <Label htmlFor="net-gw">Ağ geçidi (modem)</Label>
                  <Input id="net-gw" className="h-12 text-base" inputMode="decimal" {...set('gateway')} />
                </div>
              </div>
            </>
          )}
          {confirming && (
            <div className="rounded-lg border border-destructive/40 bg-destructive/10 p-3 text-sm">
              {form.dhcp
                ? 'Yazıcı IP adresini modemden alacak ve adresi değişebilir. Yeni adresi "Ağda yazıcı bul" ile bulmanız gerekebilir.'
                : `Yazıcı ${form.ip} adresine geçecek ve yeniden başlayacak. Bu adres başka bir cihazda kullanılıyorsa yazıcıya ulaşılamaz.`}{' '}
              Emin misiniz?
            </div>
          )}
          <DialogActions>
            <Button type="button" variant="outline" className="h-12" onClick={onClose}>
              Vazgeç
            </Button>
            <Button className="h-12" variant={confirming ? 'destructive' : 'default'} disabled={save.isPending}>
              {save.isPending ? 'Gönderiliyor…' : confirming ? 'Evet, uygula' : 'Kaydet'}
            </Button>
          </DialogActions>
        </form>
      )}
    </ResponsiveDialog>
  )
}

/* ------------------------------------------------------------ Ağ taraması */

export function NetworkScanCard({ onUse }: { onUse: (target: Target, host: string, port: number) => void }) {
  const [extraPorts, setExtraPorts] = useState('')
  const [result, setResult] = useState<(ScanResult & { allDevices: boolean }) | null>(null)

  const scan = useMutation({
    mutationFn: async (allDevices: boolean) => {
      const ports = extraPorts
        .split(/[\s,;]+/)
        .map(Number)
        .filter((p) => Number.isInteger(p) && p > 0 && p <= 65535)
      const found = await api.post<ScanResult>('/settings/printing/scan', { allDevices, extraPorts: ports })
      return { ...found, allDevices }
    },
    onSuccess: setResult,
  })

  return (
    <Card className="gap-4 p-5">
      <div className="flex items-center gap-3">
        <span className="flex size-10 shrink-0 items-center justify-center rounded-full bg-primary/10 text-primary">
          <Radar className="size-5" />
        </span>
        <div>
          <h2 className="font-semibold">Ağda yazıcı bul</h2>
          <p className="text-sm text-muted-foreground">
            Yerel ağı tarar. 9100–9103 portlarına bakılır; yazıcınız farklı bir portta çalışıyorsa aşağıya ekleyin.
          </p>
        </div>
      </div>
      <div className="flex flex-col gap-1.5">
        <Label htmlFor="scan-ports">Ek portlar (isteğe bağlı)</Label>
        <Input
          id="scan-ports"
          className="h-12 text-base"
          inputMode="numeric"
          placeholder="Ör. 4000, 9200"
          value={extraPorts}
          onChange={(e) => setExtraPorts(e.target.value)}
        />
      </div>
      <div className="grid grid-cols-2 gap-2">
        <Button type="button" className="h-11" disabled={scan.isPending} onClick={() => scan.mutate(false)}>
          <Printer /> {scan.isPending && scan.variables === false ? 'Taranıyor…' : 'Yazıcıları tara'}
        </Button>
        <Button type="button" variant="outline" className="h-11" disabled={scan.isPending} onClick={() => scan.mutate(true)}>
          <Network /> {scan.isPending && scan.variables === true ? 'Taranıyor…' : 'Tüm cihazları tara'}
        </Button>
      </div>
      {scan.isPending && <p className="text-sm text-muted-foreground">Tarama 10–30 saniye sürebilir…</p>}

      {result && !scan.isPending && (
        <div className="flex flex-col gap-2">
          <p className="text-xs text-muted-foreground">
            Taranan ağ: {result.subnets.join(', ') || 'bulunamadı'} · {result.devices.length} cihaz
          </p>
          {result.devices.length === 0 && (
            <p className="rounded-lg bg-muted p-3 text-sm">
              {result.allDevices ? 'Cihaz bulunamadı.' : 'Yazıcı bulunamadı. Yazıcının açık ve aynı ağda olduğunu kontrol edin; farklı bir port kullanıyorsa ek port olarak yazın.'}
            </p>
          )}
          {result.devices.map((d) => (
            <DeviceRow key={d.ip} device={d} onUse={onUse} />
          ))}
        </div>
      )}
    </Card>
  )
}

function DeviceRow({ device: d, onUse }: { device: ScannedDevice; onUse: (target: Target, host: string, port: number) => void }) {
  const port = d.printerPort ?? d.openPorts.find((p) => p >= 9100 && p <= 9103) ?? null
  return (
    <div className="flex flex-col gap-2 rounded-lg border p-3">
      <div className="flex flex-wrap items-center gap-2">
        <span className="font-mono font-medium">{d.ip}</span>
        {d.isPrinter && <Badge>Fiş yazıcısı</Badge>}
        {d.isNetworkPrinter && <Badge variant="secondary">Ağ yazıcısı (A4)</Badge>}
        {d.hostName && <span className="text-sm text-muted-foreground">{d.hostName}</span>}
      </div>
      <p className="text-xs text-muted-foreground">
        {d.openPorts.length ? `Açık portlar: ${d.openPorts.join(', ')}` : 'Açık port yok (ping cevabı)'}
        {d.mac && ` · MAC: ${d.mac}`}
      </p>
      {d.isPrinter && port && (
        <div className="grid grid-cols-2 gap-2">
          <Button type="button" variant="outline" className="h-10" onClick={() => onUse('Receipt', d.ip, port)}>
            Fiş yazıcısı yap
          </Button>
          <Button type="button" variant="outline" className="h-10" onClick={() => onUse('Kitchen', d.ip, port)}>
            Mutfak yazıcısı yap
          </Button>
        </div>
      )}
    </div>
  )
}
