import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { api } from './client'
import type {
  AccountDetail,
  AccountKind,
  AccountSummary,
  Category,
  Claim,
  DailyReport,
  Reservation,
  StockItem,
  Courier,
  StaffRow,
  CashSession,
  CurrentCash,
  ExpenseList,
  KitchenSettings,
  TrendyolHistoryResponse,
  PeriodReportResponse,
  DiscountKind,
  MailSettings,
  SalesFilter,
  SalesResponse,
  Reason,
  RemoteList,
  Review,
  TrendyolMenu,
  TrendyolOrder,
  TrendyolSettings,
  TrendyolStatus,
  TrendyolStore,
  ManagedUser,
  Order,
  OrderChannel,
  PaymentMethod,
  PrintSettings,
  StatusCheck,
  Table,
} from './types'

// Diğer tabletlerdeki değişiklikleri görmek için 3 saniyede bir yenilenir (sekme arka plandayken durur).
// Tek restoran ve birkaç cihaz için yeterli; SignalR'ın getireceği karmaşıklığa değmez.
const LIVE_REFRESH_MS = 3000

export const keys = {
  menu: ['menu'] as const,
  tables: ['tables'] as const,
  orders: ['orders'] as const,
  order: (id: number) => ['orders', id] as const,
  openOrders: ['orders', 'open'] as const,
  report: (date: string) => ['report', date] as const,
  periodReport: (from: string, to: string) => ['report', 'period', from, to] as const,
  sales: (filter: SalesFilter) => ['sales', filter] as const,
  me: ['me'] as const,
  accounts: (kind: AccountKind) => ['accounts', kind] as const,
  account: (id: number) => ['accounts', 'detail', id] as const,
  users: ['users'] as const,
  printer: ['settings', 'printer'] as const,
  kitchen: ['settings', 'kitchen'] as const,
  cash: ['cash'] as const,
  expenses: ['expenses'] as const,
  mail: ['settings', 'mail'] as const,
  quickNotes: ['settings', 'quick-notes'] as const,
  trendyol: ['trendyol'] as const,
  trendyolSettings: ['settings', 'trendyol'] as const,
  systemStatus: ['system', 'status'] as const,
}

export const useMenu = () =>
  useQuery({ queryKey: keys.menu, queryFn: () => api.get<Category[]>('/menu') })

export const useTables = () =>
  useQuery({ queryKey: keys.tables, queryFn: () => api.get<Table[]>('/tables'), refetchInterval: LIVE_REFRESH_MS })

export const useOpenOrders = () =>
  useQuery({
    queryKey: keys.openOrders,
    queryFn: () => api.get<Order[]>('/orders?status=Open'),
    refetchInterval: LIVE_REFRESH_MS,
  })

export const useOrder = (id: number) =>
  useQuery({ queryKey: keys.order(id), queryFn: () => api.get<Order>(`/orders/${id}`), refetchInterval: LIVE_REFRESH_MS })

export const usePeriodReport = (from: string, to: string) =>
  useQuery({
    queryKey: keys.periodReport(from, to),
    queryFn: () => api.get<PeriodReportResponse>(`/reports/period?from=${from}&to=${to}`),
    placeholderData: keepPreviousData,
    enabled: !!from && !!to && from <= to,
  })

export const useDailyReport = (date: string) =>
  useQuery({ queryKey: keys.report(date), queryFn: () => api.get<DailyReport>(`/reports/daily?date=${date}`) })

export const useSales = (filter: SalesFilter) =>
  useQuery({
    queryKey: keys.sales(filter),
    queryFn: () => {
      const params = new URLSearchParams(
        Object.entries(filter).filter((e): e is [string, string] => typeof e[1] === 'string' && e[1] !== ''),
      )
      return api.get<SalesResponse>(`/sales?${params}`)
    },
    placeholderData: keepPreviousData,
  })

export const useAccounts = (kind: AccountKind, enabled = true) =>
  useQuery({ queryKey: keys.accounts(kind), queryFn: () => api.get<AccountSummary[]>(`/accounts?kind=${kind}`), enabled })

export const useAccount = (id: number | null) =>
  useQuery({
    queryKey: keys.account(id ?? 0),
    queryFn: () => api.get<AccountDetail>(`/accounts/${id}`),
    enabled: id !== null,
  })

export const useUsers = () => useQuery({ queryKey: keys.users, queryFn: () => api.get<ManagedUser[]>('/users') })

export const usePrintSettings = () =>
  useQuery({ queryKey: keys.printer, queryFn: () => api.get<PrintSettings>('/settings/printing') })

/** Sık kullanılan sipariş notları; yöneticinin düzenlediği liste. */
export const useQuickNotes = () =>
  useQuery({ queryKey: keys.quickNotes, queryFn: () => api.get<string[]>('/settings/quick-notes'), staleTime: 60_000 })

export const useMailSettings = () =>
  useQuery({ queryKey: keys.mail, queryFn: () => api.get<MailSettings>('/settings/mail') })

/** Trendyol: bağlantı durumu ve bekleyen sipariş sayısı (uyarı sesi ve menü rozeti için sık yenilenir). */
export const useTrendyolStatus = (enabled = true) =>
  useQuery({ queryKey: [...keys.trendyol, 'status'], queryFn: () => api.get<TrendyolStatus>('/trendyol/status'), refetchInterval: 8000, enabled })

export const useCurrentCash = () =>
  useQuery({ queryKey: [...keys.cash, 'current'], queryFn: () => api.get<CurrentCash>('/cash/current'), refetchInterval: 30_000 })

export const useCashSessions = () =>
  useQuery({ queryKey: [...keys.cash, 'sessions'], queryFn: () => api.get<CashSession[]>('/cash/sessions?take=60') })

export const useExpenses = (from: string, to: string) =>
  useQuery({
    queryKey: [...keys.expenses, from, to],
    queryFn: () => api.get<ExpenseList>(`/expenses?from=${from}&to=${to}`),
    placeholderData: keepPreviousData,
    enabled: !!from && !!to && from <= to,
  })

export const useStaffReport = (from: string, to: string) =>
  useQuery({
    queryKey: ['report', 'staff', from, to],
    queryFn: () => api.get<StaffRow[]>(`/reports/staff?from=${from}&to=${to}`),
    placeholderData: keepPreviousData,
    enabled: !!from && !!to && from <= to,
  })

export const useCouriers = () => useQuery({ queryKey: ['couriers'], queryFn: () => api.get<Courier[]>('/couriers') })

export const useStock = (enabled = true) => useQuery({ queryKey: ['stock'], queryFn: () => api.get<StockItem[]>('/stock'), enabled })

export const useReservations = (date: string) =>
  useQuery({
    queryKey: ['reservations', date],
    queryFn: () => api.get<Reservation[]>(`/reservations?from=${date}`),
    refetchInterval: 60_000,
  })

export const useKitchenMode = () =>
  useQuery({
    queryKey: keys.kitchen,
    queryFn: () => api.get<KitchenSettings>('/settings/kitchen'),
    staleTime: 60_000,
    select: (s) => s.mode,
  })

/** Mutfak ekranı kullanılıyor mu (çıktı Ekran ya da İkisi). */
export const useKitchenOutput = () =>
  useQuery({
    queryKey: keys.kitchen,
    queryFn: () => api.get<KitchenSettings>('/settings/kitchen'),
    staleTime: 60_000,
    select: (s) => s.output,
  })

export const useTrendyolHistory = (from: string, to: string) =>
  useQuery({
    queryKey: [...keys.trendyol, 'history', from, to],
    queryFn: () => api.get<TrendyolHistoryResponse>(`/trendyol/orders/history?from=${from}&to=${to}`),
    placeholderData: keepPreviousData,
    enabled: !!from && !!to && from <= to,
  })

export const useTrendyolOrders = () =>
  useQuery({ queryKey: [...keys.trendyol, 'orders'], queryFn: () => api.get<TrendyolOrder[]>('/trendyol/orders'), refetchInterval: 5000 })

export const useTrendyolSettings = () =>
  useQuery({ queryKey: keys.trendyolSettings, queryFn: () => api.get<TrendyolSettings>('/settings/trendyol') })

export const useTrendyolRestaurant = () =>
  useQuery({ queryKey: [...keys.trendyol, 'restaurant'], queryFn: () => api.get<TrendyolStore>('/trendyol/restaurant'), retry: false })

export const useTrendyolMenu = () =>
  useQuery({ queryKey: [...keys.trendyol, 'menu'], queryFn: () => api.get<TrendyolMenu>('/trendyol/menu'), retry: false })

export const useTrendyolClaims = () =>
  useQuery({ queryKey: [...keys.trendyol, 'claims'], queryFn: () => api.get<RemoteList<Claim>>('/trendyol/claims'), refetchInterval: 60_000, retry: false })

export const useTrendyolReviews = () =>
  useQuery({ queryKey: [...keys.trendyol, 'reviews'], queryFn: () => api.get<RemoteList<Review>>('/trendyol/reviews'), retry: false })

export const useReasons = (kind: 'reject-reasons' | 'claim-reject-reasons') =>
  useQuery({ queryKey: [...keys.trendyol, kind], queryFn: () => api.get<Reason[]>(`/trendyol/${kind}`), staleTime: Infinity })

/** Her açılışta yeniden kontrol eder; eski sonucu göstermesin. */
export const useSystemStatus = () =>
  useQuery({ queryKey: keys.systemStatus, queryFn: () => api.get<StatusCheck[]>('/system/status'), gcTime: 0 })

export const orderApi = {
  create: (channel: OrderChannel, tableId?: number, customerId?: number) => api.post<Order>('/orders', { channel, tableId, customerId }),
  addItem: (id: number, productId: number, options?: { note?: string; optionIds?: number[]; quantity?: number }) =>
    api.post<Order>(`/orders/${id}/items`, {
      productId,
      quantity: options?.quantity ?? 1,
      note: options?.note || undefined,
      optionIds: options?.optionIds?.length ? options.optionIds : undefined,
    }),
  changeItem: (id: number, itemId: number, change: { quantityChange?: number; isComplimentary?: boolean; note?: string }) =>
    api.patch<Order>(`/orders/${id}/items/${itemId}`, change),
  removeOne: (id: number, productId: number) => api.post<Order>(`/orders/${id}/products/${productId}/remove-one`),
  cancelItem: (id: number, itemId: number) => api.delete<Order>(`/orders/${id}/items/${itemId}`),
  applyDiscount: (id: number, kind: DiscountKind, value: number) =>
    api.put<Order>(`/orders/${id}/discount`, { kind, value }),
  removeDiscount: (id: number) => api.delete<Order>(`/orders/${id}/discount`),
  pay: (id: number, amount: number, method: PaymentMethod, accountId?: number) =>
    api.post<Order>(`/orders/${id}/payments`, { amount, method, accountId }),
  /** Seçilen ürünlerin hesabını ayrı öder; tutarı sunucu hesaplar. */
  payItems: (id: number, items: { itemId: number; quantity: number }[], method: PaymentMethod, accountId?: number) =>
    api.post<Order>(`/orders/${id}/payments/items`, { items, method, accountId }),
  close: (id: number) => api.post<Order>(`/orders/${id}/close`),
  move: (id: number, tableId: number) => api.post<Order>(`/orders/${id}/move`, { tableId }),
  cancel: (id: number) => api.post<Order>(`/orders/${id}/cancel`),
  sendToKitchen: (id: number) => api.post<Order>(`/orders/${id}/send-to-kitchen`),
  printBill: (id: number) => api.post<void>(`/orders/${id}/print-bill`),
}

// Sipariş işlemleri aynı "scope"ta sırayla gönderilir: hızlı art arda dokunuşlarda
// istekler yarışıp birbirinin sonucunu ezmez.
const ORDER_SCOPE = { id: 'order-changes' }

/** Sunucudan dönen güncel siparişi önbelleğe yazar, masa planını tazeler. */
function useStoreOrder() {
  const queryClient = useQueryClient()
  return (order: Order) => {
    queryClient.setQueryData(keys.order(order.id), order)
    queryClient.invalidateQueries({ queryKey: keys.tables })
    queryClient.invalidateQueries({ queryKey: keys.openOrders })
  }
}

/** Siparişi değiştiren her işlem. */
export function useOrderMutation() {
  const storeOrder = useStoreOrder()
  return useMutation({
    scope: ORDER_SCOPE,
    mutationFn: (action: () => Promise<Order>) => action(),
    onSuccess: storeOrder,
  })
}

/**
 * Menüden ürün ekle / bir azalt. Sunucu cevabını beklemeden ekrandaki adet hemen
 * değişsin diye bekleyen değişiklikler ürün bazında sayılır (iyimser güncelleme).
 */
export function useProductTaps(orderId: number) {
  const storeOrder = useStoreOrder()
  const [pending, setPending] = useState<Record<number, number>>({})
  const adjust = (productId: number, delta: number) =>
    setPending((p) => ({ ...p, [productId]: (p[productId] ?? 0) + delta }))

  const mutation = useMutation({
    scope: ORDER_SCOPE,
    mutationFn: ({ productId, delta, optionIds, quantity }: TapRequest) =>
      delta > 0 ? orderApi.addItem(orderId, productId, { optionIds, quantity }) : orderApi.removeOne(orderId, productId),
    onMutate: ({ productId, delta, quantity }) => adjust(productId, delta * quantity),
    onSuccess: storeOrder,
    onSettled: (_order, _error, { productId, delta, quantity }) => adjust(productId, -delta * quantity),
  })

  return {
    pending,
    add: (productId: number) => mutation.mutate({ productId, delta: 1, quantity: 1 }),
    /** Seçenekli ürün: seçilen seçenekler ve adetle eklenir. */
    addWithOptions: (productId: number, optionIds: number[], quantity: number) =>
      mutation.mutate({ productId, delta: 1, optionIds, quantity }),
    removeOne: (productId: number) => mutation.mutate({ productId, delta: -1, quantity: 1 }),
  }
}

type TapRequest = { productId: number; delta: 1 | -1; quantity: number; optionIds?: number[] }

/** Menü / masa yönetimi gibi basit kayıt işlemleri; bitince ilgili listeyi yeniler. */
export function useSaveMutation(invalidate: readonly unknown[]) {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (action: () => Promise<unknown>) => action(),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: invalidate }),
  })
}
