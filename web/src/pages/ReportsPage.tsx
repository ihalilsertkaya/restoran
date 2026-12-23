import { useSearchParams } from 'react-router'
import { cn } from '@/lib/utils'
import PeriodReportPage from './PeriodReportPage'
import ReportPage from './ReportPage'
import StaffReportPage from './StaffReportPage'

const VIEWS = [
  { value: 'day', label: 'Gün sonu' },
  { value: 'period', label: 'Haftalık / aylık' },
  { value: 'staff', label: 'Personel' },
] as const

/** Gün sonu ve dönem (haftalık, aylık, aralık) raporları tek menüde. */
export default function ReportsPage() {
  const [params, setParams] = useSearchParams()
  const requested = params.get('view')
  const view = requested === 'period' || requested === 'staff' ? requested : 'day'
  return (
    <div className="space-y-4">
      <div className="mx-auto flex max-w-5xl">
        <div role="tablist" className="inline-flex rounded-lg bg-muted p-1">
          {VIEWS.map((v) => (
            <button
              key={v.value}
              type="button"
              role="tab"
              aria-selected={view === v.value}
              className={cn(
                'h-9 rounded-md px-4 text-sm font-medium text-muted-foreground transition-colors',
                view === v.value && 'bg-background text-foreground shadow-sm',
              )}
              onClick={() => setParams(v.value === 'day' ? {} : { view: v.value }, { replace: true })}
            >
              {v.label}
            </button>
          ))}
        </div>
      </div>
      {view === 'period' && <PeriodReportPage />}
      {view === 'staff' && <StaffReportPage />}
      {view === 'day' && <ReportPage />}
    </div>
  )
}
