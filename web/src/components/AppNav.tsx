import { LogOut, Menu, UtensilsCrossed, type LucideIcon } from 'lucide-react'
import { useState } from 'react'
import { NavLink, useLocation } from 'react-router'
import { Button } from '@/components/ui/button'
import { Drawer, DrawerContent, DrawerHeader, DrawerTitle } from '@/components/ui/drawer'
import { cn } from '@/lib/utils'

export type NavGroup = 'service' | 'cash' | 'manage'

export interface NavItem {
  to: string
  label: string
  short: string
  icon: LucideIcon
  group: NavGroup
  badge: number
}

const GROUP_LABELS: Record<NavGroup, string> = { service: 'Servis', cash: 'Kasa', manage: 'Yönetim' }
const GROUPS: NavGroup[] = ['service', 'cash', 'manage']

interface UserInfo {
  name: string
  role: string
  onLogout: () => void
}

function Badge({ count, className }: { count: number; className?: string }) {
  if (count <= 0) return null
  return <span className={cn('rounded-full bg-primary px-1.5 text-xs font-bold text-primary-foreground', className)}>{count}</span>
}

/**
 * Tablet ve masaüstünde solda sabit menü. lg ve üstünde başlıklı ve yazılı,
 * daha dar ekranlarda sadece ikon (üzerine gelince adı görünür).
 */
export function SideNav({ items, user }: { items: NavItem[]; user: UserInfo }) {
  return (
    <aside className="sticky top-0 hidden h-dvh w-16 shrink-0 flex-col border-r bg-card sm:flex lg:w-56">
      <div className="flex h-14 items-center justify-center gap-2 border-b font-semibold lg:justify-start lg:px-4">
        <UtensilsCrossed className="size-5 text-primary" />
        <span className="hidden lg:inline">Restoran</span>
      </div>
      <nav className="flex min-h-0 flex-1 flex-col gap-4 overflow-y-auto px-2 py-3">
        {GROUPS.map((group) => {
          const groupItems = items.filter((i) => i.group === group)
          if (groupItems.length === 0) return null
          return (
            <div key={group} className="flex flex-col gap-0.5">
              <span className="hidden px-3 pb-1 text-xs font-medium tracking-wide text-muted-foreground uppercase lg:block">{GROUP_LABELS[group]}</span>
              <span className="mx-3 mb-1 border-t lg:hidden" aria-hidden />
              {groupItems.map(({ to, label, icon: Icon, badge }) => (
                <NavLink
                  key={to}
                  to={to}
                  end={to === '/'}
                  title={label}
                  className={({ isActive }) =>
                    cn(
                      'relative flex h-11 items-center justify-center gap-3 rounded-lg px-3 text-sm font-medium text-muted-foreground hover:bg-muted/60 hover:text-foreground lg:justify-start',
                      isActive && 'bg-primary/10 text-primary hover:bg-primary/10 hover:text-primary',
                    )
                  }
                >
                  <Icon className="size-5 shrink-0" />
                  <span className="hidden flex-1 truncate lg:inline">{label}</span>
                  <Badge count={badge} className="absolute top-1 right-1 lg:static" />
                </NavLink>
              ))}
            </div>
          )
        })}
      </nav>
      <div className="flex items-center justify-center gap-2 border-t p-2 lg:justify-between lg:px-3">
        <div className="hidden min-w-0 leading-tight lg:block">
          <p className="truncate text-sm font-medium">{user.name}</p>
          <p className="text-xs text-muted-foreground">{user.role}</p>
        </div>
        <Button variant="ghost" size="icon-lg" onClick={user.onLogout} aria-label="Çıkış yap" title={`Çıkış yap (${user.name})`}>
          <LogOut />
        </Button>
      </div>
    </aside>
  )
}

/** Telefonda üstte ince başlık: kim giriş yaptı ve çıkış. */
export function MobileHeader({ user }: { user: UserInfo }) {
  return (
    <header className="sticky top-0 z-30 flex h-12 items-center gap-2 border-b bg-card px-4 sm:hidden">
      <UtensilsCrossed className="size-5 text-primary" />
      <span className="font-semibold">Restoran</span>
      <span className="ml-auto truncate text-sm text-muted-foreground">{user.name}</span>
      <Button variant="ghost" size="icon" onClick={user.onLogout} aria-label="Çıkış yap">
        <LogOut />
      </Button>
    </header>
  )
}

/** Telefonda alt çubuk: en çok kullanılan 3 sayfa + "Diğer" (gerekirse). */
export function BottomNav({ items }: { items: NavItem[] }) {
  const [moreOpen, setMoreOpen] = useState(false)
  const location = useLocation()
  if (items.length <= 1) return null
  const needsMore = items.length > 4
  const primary = needsMore ? items.slice(0, 3) : items
  const rest = needsMore ? items.slice(3) : []
  const restActive = rest.some((i) => (i.to === '/' ? location.pathname === '/' : location.pathname.startsWith(i.to)))
  const restBadge = rest.reduce((sum, i) => sum + i.badge, 0)
  const tabClass = 'relative flex flex-1 flex-col items-center gap-1 text-[11px] font-medium text-muted-foreground'

  return (
    <>
      <nav className="pb-safe fixed inset-x-0 bottom-0 z-30 flex border-t bg-card pt-2 sm:hidden">
        {primary.map(({ to, short, icon: Icon, badge }) => (
          <NavLink key={to} to={to} end={to === '/'} className={({ isActive }) => cn(tabClass, isActive && 'text-primary')}>
            <Icon className="size-5" />
            <Badge count={badge} className="absolute top-[-4px] right-[22%] text-[10px]" />
            {short}
          </NavLink>
        ))}
        {needsMore && (
          <button className={cn(tabClass, restActive && 'text-primary')} onClick={() => setMoreOpen(true)}>
            <Menu className="size-5" />
            <Badge count={restBadge} className="absolute top-[-4px] right-[22%] text-[10px]" />
            Diğer
          </button>
        )}
      </nav>
      <Drawer open={moreOpen} onOpenChange={setMoreOpen}>
        <DrawerContent>
          <DrawerHeader className="text-left">
            <DrawerTitle>Diğer sayfalar</DrawerTitle>
          </DrawerHeader>
          <div className="pb-safe flex flex-col gap-4 px-4 pb-6">
            {GROUPS.map((group) => {
              const groupItems = rest.filter((i) => i.group === group)
              if (groupItems.length === 0) return null
              return (
                <div key={group} className="flex flex-col gap-1">
                  <span className="text-xs font-medium tracking-wide text-muted-foreground uppercase">{GROUP_LABELS[group]}</span>
                  <div className="grid grid-cols-3 gap-2">
                    {groupItems.map(({ to, label, icon: Icon, badge }) => (
                      <NavLink
                        key={to}
                        to={to}
                        onClick={() => setMoreOpen(false)}
                        className={({ isActive }) =>
                          cn('relative flex h-20 flex-col items-center justify-center gap-1.5 rounded-xl border text-center text-xs font-medium', isActive && 'border-primary bg-primary/5 text-primary')
                        }
                      >
                        <Icon className="size-6" />
                        {label}
                        <Badge count={badge} className="absolute top-1 right-1 text-[10px]" />
                      </NavLink>
                    ))}
                  </div>
                </div>
              )
            })}
          </div>
        </DrawerContent>
      </Drawer>
    </>
  )
}
