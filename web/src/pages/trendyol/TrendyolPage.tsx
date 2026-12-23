import { Tabs, TabsContent, TabsList, TabsTrigger } from '@/components/ui/tabs'
import { Link } from 'react-router'
import { useTrendyolStatus } from '../../api/queries'
import { useAuth } from '../../auth-context'
import TrendyolClaims from './TrendyolClaims'
import TrendyolHistory from './TrendyolHistory'
import TrendyolMenu from './TrendyolMenu'
import TrendyolOrders from './TrendyolOrders'
import TrendyolRestaurant from './TrendyolRestaurant'
import TrendyolReviews from './TrendyolReviews'

/** Trendyol Yemek: siparişler, iadeler, yorumlar, menü eşleme ve restoran ayarları. */
export default function TrendyolPage() {
  const { isAdmin } = useAuth()
  const status = useTrendyolStatus()

  if (status.data && !status.data.enabled)
    return (
      <div className="mx-auto max-w-lg rounded-xl border border-dashed p-8 text-center">
        <p className="font-medium">Trendyol Yemek entegrasyonu kapalı.</p>
        <p className="mt-1 text-sm text-muted-foreground">
          {isAdmin ? (
            <>
              API bilgilerini <Link to="/settings" className="text-primary underline">Ayarlar → Trendyol</Link> bölümüne girerek açabilirsiniz.
            </>
          ) : (
            'Yönetici, Ayarlar → Trendyol bölümünden açabilir.'
          )}
        </p>
      </div>
    )

  return (
    <Tabs defaultValue="orders" className="gap-4">
      <TabsList className="flex h-11 w-full flex-wrap sm:w-fit">
        <TabsTrigger value="orders" className="px-4 text-base">
          Siparişler{status.data && status.data.pendingCount > 0 ? ` (${status.data.pendingCount})` : ''}
        </TabsTrigger>
        <TabsTrigger value="history" className="px-4 text-base">
          Geçmiş
        </TabsTrigger>
        <TabsTrigger value="claims" className="px-4 text-base">
          İadeler
        </TabsTrigger>
        <TabsTrigger value="reviews" className="px-4 text-base">
          Yorumlar
        </TabsTrigger>
        {isAdmin && (
          <TabsTrigger value="menu" className="px-4 text-base">
            Menü
          </TabsTrigger>
        )}
        <TabsTrigger value="restaurant" className="px-4 text-base">
          Restoran
        </TabsTrigger>
      </TabsList>
      <TabsContent value="orders">
        <TrendyolOrders />
      </TabsContent>
      <TabsContent value="history">
        <TrendyolHistory />
      </TabsContent>
      <TabsContent value="claims">
        <TrendyolClaims />
      </TabsContent>
      <TabsContent value="reviews">
        <TrendyolReviews />
      </TabsContent>
      {isAdmin && (
        <TabsContent value="menu">
          <TrendyolMenu />
        </TabsContent>
      )}
      <TabsContent value="restaurant">
        <TrendyolRestaurant />
      </TabsContent>
    </Tabs>
  )
}
