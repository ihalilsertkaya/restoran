import { createContext, useContext } from 'react'
import type { User, UserRole } from './api/types'

export const ROLE_LABELS: Record<UserRole, string> = { Waiter: 'Garson', Cashier: 'Kasa', Admin: 'Yönetici' }

export interface Auth {
  user: User
  /** Kasa veya yönetici: indirim, ikram, borca yazma, finans, gün sonu. */
  isCashier: boolean
  /** Sadece yönetici: menü, masalar, kullanıcılar, ayarlar. */
  isAdmin: boolean
  logout: () => Promise<void>
}

export const AuthContext = createContext<Auth | null>(null)

/** Giriş yapmış kullanıcı ve yetkileri (AuthGate içinde kullanılır). */
export function useAuth() {
  const auth = useContext(AuthContext)
  if (!auth) throw new Error('useAuth AuthGate içinde kullanılmalı')
  return auth
}
