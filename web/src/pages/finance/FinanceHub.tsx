import { useSearchParams } from 'react-router'
import { cn } from '@/lib/utils'
import CashView from './CashView'
import ExpensesView from './ExpensesView'
import FinancePage from './FinancePage'

const VIEWS = [
  { value: 'cash', label: 'Kasa' },
  { value: 'expenses', label: 'Giderler' },
  { value: 'accounts', label: 'Cariler' },
] as const

type View = (typeof VIEWS)[number]['value']

/** Finans: kasa açılış/kapanış, giderler ve cari hesaplar (müşteri / tedarikçi). */
export default function FinanceHub() {
  const [params, setParams] = useSearchParams()
  const requested = params.get('view')
  // Cari hesap sayfasından dönüşte (?kind=...) cariler açılır.
  const view: View = VIEWS.some((v) => v.value === requested) ? (requested as View) : params.has('kind') ? 'accounts' : 'cash'
  return (
    <div className="mx-auto flex max-w-3xl flex-col gap-4">
      <div role="tablist" className="grid grid-cols-3 rounded-lg bg-muted p-1">
        {VIEWS.map((v) => (
          <button
            key={v.value}
            type="button"
            role="tab"
            aria-selected={view === v.value}
            className={cn('h-10 rounded-md text-base font-medium text-muted-foreground', view === v.value && 'bg-background text-foreground shadow-sm')}
            onClick={() => setParams({ view: v.value }, { replace: true })}
          >
            {v.label}
          </button>
        ))}
      </div>
      {view === 'cash' && <CashView />}
      {view === 'expenses' && <ExpensesView />}
      {view === 'accounts' && <FinancePage />}
    </div>
  )
}
