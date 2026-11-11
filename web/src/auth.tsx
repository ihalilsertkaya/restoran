import { useQuery, useQueryClient } from '@tanstack/react-query'
import { useEffect, type ReactNode } from 'react'
import { api, UNAUTHORIZED_EVENT } from './api/client'
import { keys } from './api/queries'
import type { User } from './api/types'
import { AuthContext, type Auth } from './auth-context'
import LoginPage from './pages/LoginPage'

/** Giriş yapılmamışsa giriş ekranını, yapılmışsa uygulamayı gösterir. */
export function AuthGate({ children }: { children: ReactNode }) {
  const queryClient = useQueryClient()
  const me = useQuery({
    queryKey: keys.me,
    queryFn: () => api.get<User>('/auth/me'),
    retry: false,
    staleTime: Infinity,
  })

  // Herhangi bir istek 401 alırsa (oturum süresi doldu, kullanıcı pasife alındı) giriş ekranına dön.
  useEffect(() => {
    const onUnauthorized = () => queryClient.setQueryData(keys.me, null)
    window.addEventListener(UNAUTHORIZED_EVENT, onUnauthorized)
    return () => window.removeEventListener(UNAUTHORIZED_EVENT, onUnauthorized)
  }, [queryClient])

  // Kullanıcı değişince önceki kullanıcının verisi (masalar, finans...) ekranda kalmasın.
  // Oturum sorgusunun kendisi silinmez; silinirse ekran eski sorguya bağlı kalıp güncellenmez.
  function clearOtherQueries() {
    queryClient.removeQueries({ predicate: (q) => q.queryKey[0] !== keys.me[0] })
  }

  if (me.isPending) return null
  if (!me.data) {
    return (
      <LoginPage
        onLoggedIn={(user) => {
          clearOtherQueries()
          queryClient.setQueryData(keys.me, user)
        }}
      />
    )
  }

  const user = me.data
  const auth: Auth = {
    user,
    isCashier: user.role !== 'Waiter',
    isAdmin: user.role === 'Admin',
    logout: async () => {
      await api.post('/auth/logout')
      clearOtherQueries()
      queryClient.setQueryData(keys.me, null)
    },
  }

  return <AuthContext.Provider value={auth}>{children}</AuthContext.Provider>
}
