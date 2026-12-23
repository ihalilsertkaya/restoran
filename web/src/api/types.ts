// Backend'deki response record'larının karşılıkları (Features/*).

export type OrderChannel = 'DineIn' | 'Takeaway' | 'Trendyol'
export type OrderStatus = 'Open' | 'Paid' | 'Cancelled'
/** Debt: borca yaz (veresiye). */
export type PaymentMethod = 'Cash' | 'Card' | 'Iban' | 'Debt' | 'Online'
export type UserRole = 'Waiter' | 'Cashier' | 'Admin'
export type AccountKind = 'Customer' | 'Supplier'
export type EntryKind = 'Charge' | 'Payment'
export type DiscountKind = 'Percent' | 'Amount'

/** Seçenek: priceDelta ürün fiyatına eklenir (eksi olabilir: yarım porsiyon). */
export interface ProductOption {
  id: number
  name: string
  priceDelta: number
}

/** Porsiyon, ekstra, pişirme gibi seçenek grubu. */
export interface OptionGroup {
  id: number
  name: string
  isRequired: boolean
  allowMultiple: boolean
  options: ProductOption[]
}

export interface Product {
  id: number
  categoryId: number
  name: string
  price: number
  isAvailable: boolean
  sortOrder: number
  imageUrl: string | null
  optionGroups: OptionGroup[]
}

export interface Category {
  id: number
  name: string
  sortOrder: number
  products: Product[]
}

export interface Table {
  id: number
  name: string
  area: string | null
  sortOrder: number
  openOrderId: number | null
  openOrderTotal: number | null
  openedAt: string | null
}

export interface OrderItem {
  id: number
  productId: number | null
  productName: string
  unitPrice: number
  quantity: number
  lineTotal: number
  note: string | null
  isCancelled: boolean
  isComplimentary: boolean
  /** Mutfağa bildirilmemiş fark: artı yeni, eksi iptal. */
  kitchenDelta: number
  /** "Ürüne göre öde" ile ayrı ödenmiş adet. */
  settledQuantity: number
  /** Seçilen seçenekler ("Yarım, Ekstra peynir"); yoksa null. */
  options: string | null
}

export interface Payment {
  id: number
  amount: number
  method: PaymentMethod
  paidAt: string
  takenBy: string | null
}

export interface Order {
  id: number
  channel: OrderChannel
  tableId: number | null
  tableName: string | null
  status: OrderStatus
  note: string | null
  openedAt: string
  closedAt: string | null
  subtotal: number
  discountKind: DiscountKind | null
  discountValue: number
  discountAmount: number
  complimentaryAmount: number
  total: number
  paidAmount: number
  remaining: number
  /** Mutfağa gönderilmemiş yeni ürün adedi. */
  unsentCount: number
  /** Mutfağa gidecek bir değişiklik (yeni ya da iptal) var mı. */
  hasKitchenChanges: boolean
  items: OrderItem[]
  payments: Payment[]
  customerId: number | null
  customerName: string | null
  customerPhone: string | null
  deliveryAddress: string | null
  courierId: number | null
  courierName: string | null
  /** Kurye siparişi aldığı an (yolda). */
  dispatchedAt: string | null
}

export type AuditAction = 'PaymentRemoved' | 'PaymentMethodChanged' | 'Reopened' | 'CancelledWithRefund'

/** Kapanmış satışta yapılan düzeltmenin kaydı. */
export interface OrderAudit {
  id: number
  action: AuditAction
  detail: string
  reason: string
  at: string
  user: string | null
}

export interface SaleRow {
  id: number
  channel: OrderChannel
  tableName: string | null
  /** Trendyol sipariş numarası (varsa). */
  externalNumber: string | null
  customerName: string | null
  status: OrderStatus
  openedAt: string
  closedAt: string | null
  itemCount: number
  total: number
  paidAmount: number
  discountAmount: number
  methods: PaymentMethod[]
  takenBy: string | null
}

export interface SalesSummary {
  count: number
  paidCount: number
  openCount: number
  cancelledCount: number
  total: number
  byMethod: Partial<Record<PaymentMethod, number>>
  discountTotal: number
  openTotal: number
}

export interface SalesResponse {
  from: string
  to: string
  summary: SalesSummary
  sales: SaleRow[]
  /** Çok fazla satır varsa ilk 1000 döner. */
  truncated: boolean
}

export interface SalesFilter {
  from: string
  to: string
  channel?: OrderChannel
  status?: OrderStatus
  method?: PaymentMethod
}

export interface ProductSales {
  productName: string
  quantity: number
  total: number
}

export interface DailyReport {
  date: string
  paidOrderCount: number
  cancelledOrderCount: number
  cashTotal: number
  cardTotal: number
  ibanTotal: number
  debtTotal: number
  /** Platformda (Trendyol) önceden ödenmiş siparişler. */
  onlineTotal: number
  total: number
  customerCollections: number
  supplierPayments: number
  cashInDrawer: number
  discountTotal: number
  complimentaryTotal: number
  topProducts: ProductSales[]
  expenseTotal: number
  supplierPurchases: number
  netProfit: number
}

export interface User {
  id: number
  name: string
  role: UserRole
}

export interface ManagedUser extends User {
  isActive: boolean
}

export interface LoginScreen {
  needsSetup: boolean
  users: User[]
}

export interface AccountSummary {
  id: number
  kind: AccountKind
  name: string
  phone: string | null
  note: string | null
  isActive: boolean
  /** Pozitifse borç açık: müşteri bize, biz tedarikçiye borçluyuz. */
  balance: number
  lastEntryAt: string | null
}

export interface AccountEntry {
  id: number
  kind: EntryKind
  amount: number
  method: PaymentMethod | null
  description: string | null
  orderId: number | null
  date: string
  createdBy: string | null
}

export interface AccountDetail {
  account: AccountSummary
  totalCharges: number
  totalPayments: number
  entries: AccountEntry[]
}

/** Mutfak yazıcısı boşsa mutfak fişleri de fiş yazıcısından çıkar. */
export interface PrintSettings {
  receiptHost: string | null
  receiptPort: number
  kitchenHost: string | null
  kitchenPort: number
  paperWidth: 58 | 80
  restaurantName: string | null
  receiptFooter: string | null
  /** Hesap fişinin en altında küçük yazıyla basılan tek satır. */
  receiptSignature: string | null
}

export interface PrinterStatusInfo {
  online: boolean
  coverOpen: boolean
  paperEnd: boolean
  paperNearEnd: boolean
  cutterError: boolean
  otherError: boolean
  summary: string
}

export interface ScannedDevice {
  ip: string
  hostName: string | null
  mac: string | null
  openPorts: number[]
  /** ESC/POS durum sorgusuna cevap veren port; fiş yazıcısı değilse null. */
  printerPort: number | null
  isPrinter: boolean
  /** IPP (631) açık normal ağ yazıcısı (A4). */
  isNetworkPrinter: boolean
}

export interface ScanResult {
  subnets: string[]
  devices: ScannedDevice[]
}

export interface PrinterNetworkConfig {
  dhcp: boolean
  ip: string
  mask: string
  gateway: string
  mac?: string | null
}

/** Şifre sunucudan geri gelmez; sadece kayıtlı olup olmadığı (hasPassword) bilinir. */
export interface MailSettings {
  host: string | null
  port: number
  user: string | null
  hasPassword: boolean
  fromAddress: string | null
  fromName: string | null
  recipients: string | null
  dailyEnabled: boolean
  dailyTime: string
  weeklyEnabled: boolean
  weeklyTime: string
  monthlyEnabled: boolean
  monthlyTime: string
  isConfigured: boolean
}

export type ReportKind = 'Daily' | 'Weekly' | 'Monthly'

/** Sistem ön kontrolünün bir satırı: Ok ✔, Warning (ayarlanmamış), Error ✘. */
export interface StatusCheck {
  id: string
  title: string
  state: 'Ok' | 'Warning' | 'Error'
  detail: string
}

/* ------------------------------------------------------------------ Trendyol Yemek */

export interface TrendyolSettings {
  enabled: boolean
  supplierId: number | null
  apiKey: string | null
  hasApiSecret: boolean
  storeId: number | null
  agentEmail: string | null
  useStage: boolean
  autoAccept: boolean
  defaultPrepMinutes: number
  syncMenu: boolean
  isConfigured: boolean
}

export interface TrendyolStatus {
  enabled: boolean
  configured: boolean
  useStage: boolean
  lastOkAt: string | null
  lastError: string | null
  pendingCount: number
  activeCount: number
  defaultPrepMinutes: number
  autoAccept: boolean
  storeId: number | null
}

export interface TrendyolOrderItem {
  name: string
  quantity: number
  unitPrice: number
  options: string | null
}

/** Platform durumu: Created (yeni), Picking (hazırlanıyor), Invoiced (hazır), Shipped (yolda), Delivered, Cancelled, UnSupplied (reddedildi). */
export type TrendyolStatusName = 'Created' | 'Picking' | 'Invoiced' | 'Shipped' | 'Delivered' | 'Cancelled' | 'UnSupplied'

export interface TrendyolOrder {
  orderId: number
  packageId: string
  orderNumber: string | null
  orderCode: string | null
  status: TrendyolStatusName
  localStatus: OrderStatus
  receivedAt: string
  acceptedAt: string | null
  preparationMinutes: number | null
  dueAt: string | null
  total: number
  externalTotal: number
  totalMismatch: boolean
  customerName: string | null
  phone: string | null
  address: string | null
  note: string | null
  paymentType: string | null
  paymentDetail: string | null
  isPrepaid: boolean
  isOwnCourier: boolean
  isStorePickup: boolean
  partialCancel: boolean
  items: TrendyolOrderItem[]
}

export interface TrendyolWorkingHour {
  dayOfWeek: string
  openingTime: string
  closingTime: string
}

export interface TrendyolStore {
  id: number
  name: string
  workingStatus: string
  deliveryType: string | null
  prepMinutes: number | null
  phone: string | null
  address: string | null
  workingHours: TrendyolWorkingHour[]
}

export interface MenuMatch {
  productId: number
  productName: string
  productPrice: number
  productAvailable: boolean
  trendyolProductId: number | null
  trendyolName: string | null
  trendyolPrice: number | null
  trendyolActive: boolean | null
}

export interface TrendyolMenuProduct {
  id: number
  name: string
  price: number
  active: boolean
}

export interface TrendyolMenu {
  matches: MenuMatch[]
  trendyolProducts: TrendyolMenuProduct[]
}

export interface RemoteList<T> {
  available: boolean
  items: T[]
  message: string | null
}

export interface ClaimItem {
  id: string
  status: string
  reason: string | null
  note: string | null
  price: number
  imageUrls: string[]
}

export interface Claim {
  id: string
  orderNumber: string | null
  createdAt: string | null
  type: string | null
  refundType: string | null
  totalPrice: number
  items: ClaimItem[]
}

export interface Review {
  reviewId: string
  createdAt: string | null
  average: number | null
  flavor: number | null
  service: number | null
  delivery: number | null
  products: string[]
  comment: string | null
  answerText: string | null
  answerStatus: string | null
  rejectReason: string | null
}

export interface Reason {
  id: number
  name: string
}

export interface DayTotal {
  date: string
  total: number
  orderCount: number
}

export interface ChannelTotal {
  channel: OrderChannel
  orderCount: number
  total: number
}

export interface HourTotal {
  hour: number
  orderCount: number
  total: number
}

/** Bir dönemin toplamları (haftalık, aylık, seçili aralık). */
export interface PeriodReport {
  from: string
  to: string
  paidOrderCount: number
  cancelledOrderCount: number
  cashTotal: number
  cardTotal: number
  ibanTotal: number
  debtTotal: number
  onlineTotal: number
  total: number
  customerCollections: number
  supplierPayments: number
  cashInDrawer: number
  discountTotal: number
  complimentaryTotal: number
  topProducts: ProductSales[]
  days: DayTotal[]
  byChannel: ChannelTotal[]
  byHour: HourTotal[]
  expenseTotal: number
  expensesByCategory: ExpenseCategoryTotal[]
  supplierPurchases: number
  netProfit: number
}

export interface PeriodReportResponse {
  report: PeriodReport
  previousFrom: string
  previousTo: string
  previousTotal: number
}

/** Mutfak fişi: Kapalı (hiç basılmaz), Elle (Mutfağa gönder düğmesi), Otomatik (çıkarken / ödemede kendiliğinden). */
export type KitchenMode = 'Off' | 'Manual' | 'Auto'

export type KitchenOutput = 'Printer' | 'Screen' | 'Both'

export interface KitchenSettings {
  mode: KitchenMode
  output: KitchenOutput
}

export interface TrendyolHistoryResponse {
  orders: TrendyolOrder[]
  truncated: boolean
}

export type CashMovementKind = 'In' | 'Out'

export interface CashBreakdown {
  openingCash: number
  cashSales: number
  customerCollections: number
  supplierPayments: number
  expenses: number
  movementsIn: number
  movementsOut: number
  expectedCash: number
}

export interface CashMovement {
  id: number
  kind: CashMovementKind
  amount: number
  reason: string
  at: string
  user: string | null
}

/** Kasa günü: açılış, hareketler, kapanışta sayım ve fark. */
export interface CashSession {
  id: number
  openedAt: string
  openedBy: string | null
  openingNote: string | null
  closedAt: string | null
  closedBy: string | null
  closingNote: string | null
  countedCash: number | null
  difference: number | null
  breakdown: CashBreakdown
  movements: CashMovement[]
}

export interface CurrentCash {
  session: CashSession | null
  lastCountedCash: number | null
}

export type ExpenseCategory =
  | 'Rent'
  | 'Electricity'
  | 'Water'
  | 'NaturalGas'
  | 'BottledGas'
  | 'Salary'
  | 'Internet'
  | 'Tax'
  | 'Maintenance'
  | 'Cleaning'
  | 'Packaging'
  | 'Other'

export interface Expense {
  id: number
  date: string
  category: ExpenseCategory
  amount: number
  method: PaymentMethod
  description: string | null
  createdAt: string
  createdBy: string | null
}

export interface ExpenseCategoryTotal {
  category: ExpenseCategory
  total: number
}

export interface ExpenseList {
  expenses: Expense[]
  total: number
  byCategory: ExpenseCategoryTotal[]
}

/** Personel raporu satırı. */
export interface StaffRow {
  user: string
  ordersOpened: number
  itemsAdded: number
  addedAmount: number
  itemsRemoved: number
  removedAmount: number
  itemsCancelled: number
  cancelledAmount: number
  complimentaryAmount: number
  ordersCancelled: number
  ordersCancelledAmount: number
  paymentCount: number
  paymentTotal: number
  corrections: number
}

/** Telefonla paket sipariş veren müşteri. */
export interface Customer {
  id: number
  phone: string
  name: string
  address: string | null
  directions: string | null
  note: string | null
  orderCount: number
  orderTotal: number
  lastOrderAt: string | null
}

export interface CustomerOrder {
  id: number
  openedAt: string
  status: OrderStatus
  total: number
  items: string
}

export interface CustomerLookup {
  customer: Customer | null
  recentOrders: CustomerOrder[]
}

export interface Courier {
  id: number
  name: string
  phone: string | null
  isActive: boolean
}

export type StockMovementKind = 'Purchase' | 'Sale' | 'Waste' | 'Count'

export interface StockItem {
  id: number
  name: string
  unit: string
  quantity: number
  minQuantity: number
  isActive: boolean
  isLow: boolean
  /** Reçetesinde bu malzeme olan ürün sayısı. */
  productCount: number
}

export interface StockMovement {
  id: number
  at: string
  kind: StockMovementKind
  quantity: number
  orderId: number | null
  note: string | null
  user: string | null
}

export interface RecipeLine {
  stockItemId: number
  stockItemName: string
  unit: string
  quantity: number
}

export interface KitchenTicket {
  id: number
  orderId: number
  title: string
  createdAt: string
  waiter: string | null
  note: string | null
  readyAt: string | null
  lines: { quantity: number; productName: string; options: string | null; note: string | null }[]
}

export type ReservationStatus = 'Booked' | 'Seated' | 'Cancelled' | 'NoShow'

export interface Reservation {
  id: number
  at: string
  partySize: number
  name: string
  phone: string | null
  tableId: number | null
  tableName: string | null
  note: string | null
  status: ReservationStatus
  createdBy: string | null
}
