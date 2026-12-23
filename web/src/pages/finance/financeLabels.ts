import type { ExpenseCategory } from '../../api/types'

export const EXPENSE_LABELS: Record<ExpenseCategory, string> = {
  Rent: 'Kira',
  Electricity: 'Elektrik',
  Water: 'Su',
  NaturalGas: 'Doğalgaz',
  BottledGas: 'Tüp',
  Salary: 'Maaş / avans',
  Internet: 'İnternet / telefon',
  Tax: 'Vergi / SGK',
  Maintenance: 'Bakım / onarım',
  Cleaning: 'Temizlik',
  Packaging: 'Ambalaj / sarf',
  Other: 'Diğer',
}
