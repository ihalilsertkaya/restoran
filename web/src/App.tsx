import { ChartColumn, ChefHat, Contact, LayoutGrid, Package, LogOut, ReceiptText, Settings, ShoppingBag, UtensilsCrossed, Wallet, type LucideIcon } from 'lucide-react'
import { useEffect, useRef, type ReactNode } from 'react'
import { NavLink, Route, Routes, useMatch } from 'react-router'
import { Button } from '@/components/ui/button'
import { Toaster } from '@/components/ui/sonner'
import { toast } from 'sonner'
import { cn } from '@/lib/utils'
import { useKitchenOutput, useTrendyolStatus } from './api/queries'
import { AuthGate } from './auth'
import { ROLE_LABELS, useAuth } from './auth-context'
import CustomersPage from './pages/delivery/CustomersPage'
import AccountPage from './pages/finance/AccountPage'
import FinanceHub from './pages/finance/FinanceHub'
import ManagePage from './pages/manage/ManagePage'
import OrderPage from './pages/order/OrderPage'
import ReportsPage from './pages/ReportsPage'
import SalesPage from './pages/SalesPage'
import SettingsPage from './pages/SettingsPage'
import TablesPage from './pages/TablesPage'
import ReservationsPage from './pages/reservations/ReservationsPage'
import KitchenDisplayPage from './pages/kitchen/KitchenDisplayPage'
import QrMenuPage from './pages/qr/QrMenuPage'
import StockPage from './pages/stock/StockPage'
import TrendyolPage from './pages/trendyol/TrendyolPage'

type Access = 'all' | 'cashier' | 'admin'

const NAV: { to: string; label: string; short: string; icon: LucideIcon; access: Access }[] = [
  { to: '/', label: 'Masalar', short: 'Masalar', icon: LayoutGrid, access: 'all' },
  { to: '/kitchen', label: 'Mutfak', short: 'Mutfak', icon: ChefHat, access: 'all' },
  { to: '/trendyol', label: 'Trendyol', short: 'Trendyol', icon: ShoppingBag, access: 'cashier' },
  { to: '/finance', label: 'Finans', short: 'Finans', icon: Wallet, access: 'cashier' },
  { to: '/customers', label: 'Müşteriler', short: 'Müşteri', icon: Contact, access: 'cashier' },
  { to: '/stock', label: 'Stok', short: 'Stok', icon: Package, access: 'cashier' },
  { to: '/sales', label: 'Satışlar', short: 'Satışlar', icon: ReceiptText, access: 'cashier' },
  { to: '/report', label: 'Raporlar', short: 'Raporlar', icon: ChartColumn, access: 'cashier' },
  { to: '/menu', label: 'Menü ve Masalar', short: 'Menü', icon: UtensilsCrossed, access: 'admin' },
  { to: '/settings', label: 'Ayarlar', short: 'Ayarlar', icon: Settings, access: 'admin' },
]

/** Kısa iki tonluk uyarı sesi (ses dosyası gerekmez). Tarayıcı, sayfaya hiç dokunulmadıysa sesi engelleyebilir. */
function beep() {
  try {
    const context = new AudioContext()
    ;[880, 1175].forEach((frequency, i) => {
      const oscillator = context.createOscillator()
      const gain = context.createGain()
      oscillator.frequency.value = frequency
      gain.gain.value = 0.15
      oscillator.connect(gain).connect(context.destination)
      oscillator.start(context.currentTime + i * 0.22)
      oscillator.stop(context.currentTime + i * 0.22 + 0.18)
    })
    setTimeout(() => context.close(), 1000)
  } catch {
    // Ses çalınamazsa ekrandaki uyarı yeterli.
  }
}

/** Trendyol'da bekleyen sipariş varken uyarır: yeni geldiğinde bildirim, kabul edilene kadar 30 saniyede bir ses. */
function useTrendyolAlerts(enabled: boolean) {
  const status = useTrendyolStatus(enabled)
  const pending = status.data?.enabled ? status.data.pendingCount : 0
  const previous = useRef<number | null>(null)

  useEffect(() => {
    if (!status.data) return
    if (previous.current !== null && pending > previous.current) {
      beep()
      toast.info(`Yeni Trendyol siparişi! (${pending} bekliyor)`, { duration: 8000 })
    }
    previous.current = pending
  }, [pending, status.data])

  useEffect(() => {
    if (pending === 0) return
    const timer = setInterval(beep, 30_000)
    return () => clearInterval(timer)
  }, [pending])

  return { enabled: status.data?.enabled ?? false, pending }
}

export default function App() {
  // QR menü müşterinin telefonunda giriş yapılmadan açılır.
  if (useMatch('/qr')) return <QrMenuPage />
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
  const trendyol = useTrendyolAlerts(auth.isCashier)
  // Trendyol menüsü sadece entegrasyon açıksa görünür; bekleyen sipariş sayısı rozet olarak gösterilir.
  const kitchenOutput = useKitchenOutput()
  const usesKitchenScreen = kitchenOutput.data === 'Screen' || kitchenOutput.data === 'Both'
  const nav = NAV.filter(
    (item) => allowed(item.access) && (item.to !== '/trendyol' || trendyol.enabled) && (item.to !== '/kitchen' || usesKitchenScreen),
  ).map((item) => ({
    ...item,
    badge: item.to === '/trendyol' ? trendyol.pending : 0,
  }))

  const guard = (access: Access, page: ReactNode) =>
    allowed(access) ? page : <p className="p-8 text-center text-muted-foreground">Bu sayfayı görme yetkiniz yok.</p>

  return (
    <>
      {!isOrderScreen && (
        <header className="sticky top-0 z-30 flex h-14 items-center gap-4 border-b bg-card px-4">
          <span className="flex items-center gap-2 font-semibold">
            <UtensilsCrossed className="size-5 text-primary" /> Restoran
          </span>
          <nav className="no-scrollbar hidden min-w-0 flex-1 gap-1 overflow-x-auto sm:flex">
            {nav.map(({ to, label, short, icon: Icon, badge }) => (
              <NavLink
                key={to}
                to={to}
                end={to === '/'}
                className={({ isActive }) =>
                  cn(
                    'flex shrink-0 items-center gap-1.5 rounded-lg px-2.5 py-2 text-sm font-medium whitespace-nowrap text-muted-foreground hover:text-foreground',
                    isActive && 'bg-muted text-foreground',
                  )
                }
              >
                <Icon className="size-4" />
                <span className="2xl:hidden">{short}</span>
                <span className="hidden 2xl:inline">{label}</span>
                {badge > 0 && <span className="rounded-full bg-primary px-1.5 text-xs font-bold text-primary-foreground">{badge}</span>}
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
          <Route path="/kitchen" element={<KitchenDisplayPage />} />
          <Route path="/reservations" element={<ReservationsPage />} />
          <Route path="/trendyol" element={guard('cashier', <TrendyolPage />)} />
          <Route path="/finance" element={guard('cashier', <FinanceHub />)} />
          <Route path="/finance/:id" element={guard('cashier', <AccountPage />)} />
          <Route path="/customers" element={guard('cashier', <CustomersPage />)} />
          <Route path="/stock" element={guard('cashier', <StockPage />)} />
          <Route path="/sales" element={guard('cashier', <SalesPage />)} />
          <Route path="/report" element={guard('cashier', <ReportsPage />)} />
          <Route path="/menu" element={guard('admin', <ManagePage />)} />
          <Route path="/settings" element={guard('admin', <SettingsPage />)} />
          <Route path="*" element={<p className="text-muted-foreground">Sayfa bulunamadı.</p>} />
        </Routes>
      </main>

      {/* Telefonda menü alt çubukta durur (garsonda tek sayfa olduğu için gösterilmez). */}
      {!isOrderScreen && nav.length > 1 && (
        <nav
          className="pb-safe no-scrollbar fixed inset-x-0 bottom-0 z-30 flex overflow-x-auto border-t bg-card pt-2 sm:hidden"
        >
          {nav.map(({ to, short, icon: Icon, badge }) => (
            <NavLink
              key={to}
              to={to}
              end={to === '/'}
              className={({ isActive }) =>
                cn('relative flex min-w-16 flex-1 shrink-0 flex-col items-center gap-1 text-[11px] font-medium text-muted-foreground', isActive && 'text-primary')
              }
            >
              <Icon className="size-5" />
              {badge > 0 && (
                <span className="absolute top-[-4px] right-[22%] rounded-full bg-primary px-1.5 text-[10px] font-bold text-primary-foreground">{badge}</span>
              )}
              {short}
            </NavLink>
          ))}
        </nav>
      )}
    </>
  )
}
