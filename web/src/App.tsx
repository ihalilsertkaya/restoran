import { ChartColumn, LayoutGrid, LogOut, Settings, UtensilsCrossed, Wallet, type LucideIcon } from 'lucide-react'
import type { ReactNode } from 'react'
import { NavLink, Route, Routes, useMatch } from 'react-router'
import { Button } from '@/components/ui/button'
import { Toaster } from '@/components/ui/sonner'
import { cn } from '@/lib/utils'
import { AuthGate } from './auth'
import { ROLE_LABELS, useAuth } from './auth-context'
import AccountPage from './pages/finance/AccountPage'
import FinancePage from './pages/finance/FinancePage'
import ManagePage from './pages/manage/ManagePage'
import OrderPage from './pages/order/OrderPage'
import ReportPage from './pages/ReportPage'
import SettingsPage from './pages/SettingsPage'
import TablesPage from './pages/TablesPage'

type Access = 'all' | 'cashier' | 'admin'

const NAV: { to: string; label: string; short: string; icon: LucideIcon; access: Access }[] = [
  { to: '/', label: 'Masalar', short: 'Masalar', icon: LayoutGrid, access: 'all' },
  { to: '/finance', label: 'Finans', short: 'Finans', icon: Wallet, access: 'cashier' },
  { to: '/report', label: 'Gün Sonu', short: 'Gün Sonu', icon: ChartColumn, access: 'cashier' },
  { to: '/menu', label: 'Menü ve Masalar', short: 'Menü', icon: UtensilsCrossed, access: 'admin' },
  { to: '/settings', label: 'Ayarlar', short: 'Ayarlar', icon: Settings, access: 'admin' },
]

export default function App() {
  return (
    <AuthGate>
      <Shell />
      <Toaster position="top-center" richColors />
    </AuthGate>
  )
}

function Shell() {
  const auth = useAuth()
  // Adisyon ekranında üst/alt menü gösterilmez; ekranın tamamı menüye ve adisyona kalır.
  const isOrderScreen = useMatch('/orders/:id') !== null
  const allowed = (access: Access) => access === 'all' || (access === 'cashier' ? auth.isCashier : auth.isAdmin)
  const nav = NAV.filter((item) => allowed(item.access))

  const guard = (access: Access, page: ReactNode) =>
    allowed(access) ? page : <p className="p-8 text-center text-muted-foreground">Bu sayfayı görme yetkiniz yok.</p>

  return (
    <>
      {!isOrderScreen && (
        <header className="sticky top-0 z-30 flex h-14 items-center gap-6 border-b bg-card px-4">
          <span className="flex items-center gap-2 font-semibold">
            <UtensilsCrossed className="size-5 text-primary" /> Restoran
          </span>
          <nav className="hidden flex-1 gap-1 sm:flex">
            {nav.map(({ to, label, icon: Icon }) => (
              <NavLink
                key={to}
                to={to}
                end={to === '/'}
                className={({ isActive }) =>
                  cn(
                    'flex items-center gap-2 rounded-lg px-3 py-2 text-sm font-medium text-muted-foreground hover:text-foreground',
                    isActive && 'bg-muted text-foreground',
                  )
                }
              >
                <Icon className="size-4" />
                {label}
              </NavLink>
            ))}
          </nav>
          <div className="ml-auto flex items-center gap-2">
            <div className="text-right leading-tight">
              <p className="text-sm font-medium">{auth.user.name}</p>
              <p className="text-xs text-muted-foreground">{ROLE_LABELS[auth.user.role]}</p>
            </div>
            <Button variant="ghost" size="icon-lg" onClick={auth.logout} aria-label="Çıkış yap" title="Çıkış yap">
              <LogOut />
            </Button>
          </div>
        </header>
      )}

      <main className={cn('mx-auto max-w-screen-2xl', !isOrderScreen && 'p-4 pb-24 sm:pb-6')}>
        <Routes>
          <Route path="/" element={<TablesPage />} />
          <Route path="/orders/:id" element={<OrderPage />} />
          <Route path="/finance" element={guard('cashier', <FinancePage />)} />
          <Route path="/finance/:id" element={guard('cashier', <AccountPage />)} />
          <Route path="/report" element={guard('cashier', <ReportPage />)} />
          <Route path="/menu" element={guard('admin', <ManagePage />)} />
          <Route path="/settings" element={guard('admin', <SettingsPage />)} />
          <Route path="*" element={<p className="text-muted-foreground">Sayfa bulunamadı.</p>} />
        </Routes>
      </main>

      {/* Telefonda menü alt çubukta durur (garsonda tek sayfa olduğu için gösterilmez). */}
      {!isOrderScreen && nav.length > 1 && (
        <nav
          className="pb-safe fixed inset-x-0 bottom-0 z-30 grid border-t bg-card pt-2 sm:hidden"
          style={{ gridTemplateColumns: `repeat(${nav.length}, minmax(0, 1fr))` }}
        >
          {nav.map(({ to, short, icon: Icon }) => (
            <NavLink
              key={to}
              to={to}
              end={to === '/'}
              className={({ isActive }) =>
                cn('flex flex-col items-center gap-1 text-[11px] font-medium text-muted-foreground', isActive && 'text-primary')
              }
            >
              <Icon className="size-5" />
              {short}
            </NavLink>
          ))}
        </nav>
      )}
    </>
  )
}
