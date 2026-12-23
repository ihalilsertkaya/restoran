import { FileSpreadsheet } from 'lucide-react'
import { buttonVariants } from '@/components/ui/button'
import { cn } from '@/lib/utils'

/** Seçili dönemin Excel dosyasını indirir (özet, günlük, satışlar, ödemeler, ürünler, giderler). */
export function ExcelLink({ from, to, className }: { from: string; to: string; className?: string }) {
  const disabled = !from || !to || from > to
  return (
    <a
      href={disabled ? undefined : `/api/export/report.xlsx?from=${from}&to=${to}`}
      download
      aria-disabled={disabled}
      className={cn(buttonVariants({ variant: 'outline' }), 'h-10', disabled && 'pointer-events-none opacity-50', className)}
    >
      <FileSpreadsheet /> Excel
    </a>
  )
}
