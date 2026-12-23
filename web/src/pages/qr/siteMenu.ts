import { useQuery } from '@tanstack/react-query'
import { api } from '../../api/client'

export interface SiteMenuStatus {
  url: string | null
  hasKey: boolean
  lastSync: string | null
  lastError: string | null
}

export const useSiteMenuStatus = () =>
  useQuery({ queryKey: ['settings', 'site-menu'], queryFn: () => api.get<SiteMenuStatus>('/settings/site-menu'), refetchInterval: 30_000 })

/** guncelle.php adresinden menü sayfasının adresi: .../menu/guncelle.php → .../menu/ */
export const siteMenuPage = (url: string | null) => (url ? url.replace(/[^/]*$/, '') : null)
