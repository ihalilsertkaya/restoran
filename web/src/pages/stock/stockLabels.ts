import type { StockMovementKind } from '../../api/types'

export const UNITS = ['adet', 'kg', 'gr', 'lt', 'ml', 'paket', 'kasa'] as const

export const MOVEMENT_LABELS: Record<StockMovementKind, string> = {
  Purchase: 'Giriş',
  Sale: 'Satış',
  Waste: 'Fire',
  Count: 'Sayım',
}

/** 1,5 kg · 12 adet (gereksiz sıfırlar olmadan). */
export const formatQty = (quantity: number, unit?: string) =>
  `${quantity.toLocaleString('tr-TR', { maximumFractionDigits: 3 })}${unit ? ` ${unit}` : ''}`
