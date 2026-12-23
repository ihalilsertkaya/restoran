import { useEffect, useState } from 'react'
import type { PaymentMethod } from './api/types'

export const METHOD_LABELS: Record<PaymentMethod, string> = {
  Cash: 'Nakit',
  Card: 'Kredi kartı',
  Iban: 'IBAN',
  Debt: 'Veresiye',
  Online: 'Online (Trendyol)',
}

const money = new Intl.NumberFormat('tr-TR', { style: 'currency', currency: 'TRY' })

export const formatMoney = (value: number) => money.format(value)

export const formatTime = (iso: string) =>
  new Date(iso).toLocaleTimeString('tr-TR', { hour: '2-digit', minute: '2-digit' })

export const formatDateTime = (iso: string) =>
  new Date(iso).toLocaleString('tr-TR', { day: '2-digit', month: '2-digit', year: 'numeric', hour: '2-digit', minute: '2-digit' })

export const minutesSince = (iso: string, now: number) =>
  Math.max(0, Math.floor((now - new Date(iso).getTime()) / 60_000))

export function formatElapsed(iso: string, now: number) {
  const minutes = minutesSince(iso, now)
  return minutes < 60 ? `${minutes} dk` : `${Math.floor(minutes / 60)} sa ${minutes % 60} dk`
}

/** "12,50" ve "12.50" ikisi de kabul edilir; geçersizse NaN. */
export const parseAmount = (value: string) => Number(value.trim().replace(',', '.'))

/** Yerel saate göre YYYY-MM-DD. */
export function toDateInput(date: Date) {
  return `${date.getFullYear()}-${String(date.getMonth() + 1).padStart(2, '0')}-${String(date.getDate()).padStart(2, '0')}`
}

/** "Masa 3 · 25 dk" gibi süreler kendiliğinden güncellensin diye. */
export function useNow(intervalMs = 30_000) {
  const [now, setNow] = useState(() => Date.now())
  useEffect(() => {
    const timer = setInterval(() => setNow(Date.now()), intervalMs)
    return () => clearInterval(timer)
  }, [intervalMs])
  return now
}

export function useMediaQuery(query: string) {
  const [matches, setMatches] = useState(() => window.matchMedia(query).matches)
  useEffect(() => {
    const media = window.matchMedia(query)
    const onChange = () => setMatches(media.matches)
    media.addEventListener('change', onChange)
    return () => media.removeEventListener('change', onChange)
  }, [query])
  return matches
}
