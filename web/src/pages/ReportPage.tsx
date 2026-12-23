import { ChevronLeft, ChevronRight } from 'lucide-react'
import { useState } from 'react'
import { Button } from '@/components/ui/button'
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/card'
import { Input } from '@/components/ui/input'
import { Skeleton } from '@/components/ui/skeleton'
import { cn } from '@/lib/utils'
import { useDailyReport } from '../api/queries'
import { formatMoney, toDateInput } from '../format'

function shiftDay(date: string, days: number) {
  const d = new Date(`${date}T12:00:00`)
  d.setDate(d.getDate() + days)
  return toDateInput(d)
}

export default function ReportPage() {
  const [today] = useState(() => toDateInput(new Date()))
  const [date, setDate] = useState(today)
  const report = useDailyReport(date)

  return (
    <div className="mx-auto flex max-w-5xl flex-col gap-4">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <h1 className="text-xl font-semibold">Gün Sonu</h1>
        <div className="flex items-center gap-1">
          <Button variant="outline" size="icon-lg" className="size-10" onClick={() => setDate(shiftDay(date, -1))} aria-label="Önceki gün">
            <ChevronLeft />
          </Button>
          <Input type="date" className="h-10 w-auto" value={date} max={today} onChange={(e) => e.target.value && setDate(e.target.value)} />
          <Button
            variant="outline"
            size="icon-lg"
            className="size-10"
            onClick={() => setDate(shiftDay(date, 1))}
            disabled={date >= today}
            aria-label="Sonraki gün"
          >
            <ChevronRight />
          </Button>
        </div>
      </div>

      {report.isPending && <Skeleton className="h-64 rounded-xl" />}
      {report.isError && <p className="text-destructive">Rapor alınamadı: {report.error.message}</p>}

      {report.data && (
        <>
          <div className="grid grid-cols-2 gap-3 md:grid-cols-4">
            <Stat label="Toplam satış" value={formatMoney(report.data.total)} main />
            <Stat label="Nakit" value={formatMoney(report.data.cashTotal)} />
            <Stat label="Kredi kartı" value={formatMoney(report.data.cardTotal)} />
            <Stat label="IBAN" value={formatMoney(report.data.ibanTotal)} />
            <Stat label="Veresiye (borca yazılan)" value={formatMoney(report.data.debtTotal)} />
            {report.data.onlineTotal > 0 && <Stat label="Online (Trendyol, önceden ödenmiş)" value={formatMoney(report.data.onlineTotal)} />}
            <Stat label="Kapanan adisyon" value={String(report.data.paidOrderCount)} />
            <Stat label="İndirim" value={formatMoney(report.data.discountTotal)} />
            <Stat label="İkram" value={formatMoney(report.data.complimentaryTotal)} />
            <Stat label="İptal edilen sipariş" value={String(report.data.cancelledOrderCount)} />
            {report.data.expenseTotal > 0 && <Stat label="Giderler" value={formatMoney(report.data.expenseTotal)} />}
            {report.data.supplierPurchases > 0 && <Stat label="Mal alımı (tedarikçi)" value={formatMoney(report.data.supplierPurchases)} />}
            <Stat label="Net kâr" value={formatMoney(report.data.netProfit)} />
          </div>

          <Card className="gap-2 px-4 py-4">
            <h2 className="font-semibold">Kasa</h2>
            <dl className="grid grid-cols-[1fr_auto] gap-y-1.5 text-sm">
              <dt className="text-muted-foreground">Nakit satış</dt>
              <dd className="text-right tabular-nums">{formatMoney(report.data.cashTotal)}</dd>
              <dt className="text-muted-foreground">Veresiye tahsilatı (tüm yöntemler)</dt>
              <dd className="text-right tabular-nums">{formatMoney(report.data.customerCollections)}</dd>
              <dt className="text-muted-foreground">Tedarikçi ödemeleri (tüm yöntemler)</dt>
              <dd className="text-right tabular-nums">−{formatMoney(report.data.supplierPayments)}</dd>
              <dt className="border-t pt-1.5 font-semibold">Kasada olması gereken nakit</dt>
              <dd className="border-t pt-1.5 text-right text-lg font-bold tabular-nums">{formatMoney(report.data.cashInDrawer)}</dd>
            </dl>
            <p className="text-xs text-muted-foreground">Kasadaki nakit hesabına sadece nakit tahsilatlar ve nakit ödemeler girer.</p>
          </Card>

          <Card>
            <CardHeader>
              <CardTitle>En çok satanlar</CardTitle>
            </CardHeader>
            <CardContent>
              {report.data.topProducts.length === 0 ? (
                <p className="py-6 text-center text-muted-foreground">Bu gün satış yok.</p>
              ) : (
                <table className="w-full text-sm">
                  <thead className="text-xs text-muted-foreground uppercase">
                    <tr className="border-b">
                      <th className="py-2 text-left font-medium">Ürün</th>
                      <th className="py-2 text-right font-medium">Adet</th>
                      <th className="py-2 text-right font-medium">Tutar</th>
                    </tr>
                  </thead>
                  <tbody className="divide-y">
                    {report.data.topProducts.map((p) => (
                      <tr key={p.productName}>
                        <td className="py-2.5">{p.productName}</td>
                        <td className="py-2.5 text-right tabular-nums">{p.quantity}</td>
                        <td className="py-2.5 text-right tabular-nums">{formatMoney(p.total)}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              )}
            </CardContent>
          </Card>
        </>
      )}
    </div>
  )
}

function Stat({ label, value, main = false }: { label: string; value: string; main?: boolean }) {
  return (
    <Card className={cn('gap-1 px-4 py-3', main && 'col-span-2 border-primary bg-primary text-primary-foreground md:col-span-1')}>
      <span className={cn('text-xs', main ? 'text-primary-foreground/80' : 'text-muted-foreground')}>{label}</span>
      <span className="text-xl font-bold tabular-nums">{value}</span>
    </Card>
  )
}
