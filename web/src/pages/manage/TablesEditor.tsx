import { Trash2, Plus } from 'lucide-react'
import { useState, type FormEvent, type KeyboardEvent } from 'react'
import { ConfirmButton } from '@/components/ConfirmButton'
import { Button } from '@/components/ui/button'
import { Card } from '@/components/ui/card'
import { Input } from '@/components/ui/input'
import { api } from '../../api/client'
import { keys, useSaveMutation, useTables } from '../../api/queries'
import type { Table } from '../../api/types'

// Alanlar odaktan çıkınca ya da Enter'a basınca kaydedilir; ayrı "Kaydet" butonu yok.

export function TablesEditor() {
  const tables = useTables()
  const save = useSaveMutation(keys.tables)
  const [name, setName] = useState('')
  const [area, setArea] = useState('')
  const areas = [...new Set(tables.data?.map((t) => t.area).filter((a): a is string => !!a))]

  function addTable(e: FormEvent) {
    e.preventDefault()
    save.mutate(() => api.post('/tables', { name, area: area || null, sortOrder: (tables.data?.length ?? 0) + 1 }), {
      onSuccess: () => setName(''),
    })
  }

  return (
    <Card className="gap-0 overflow-hidden py-0">
      <form className="flex gap-2 border-b bg-muted/30 p-3" onSubmit={addTable}>
        <Input className="h-11 text-base" placeholder="Masa adı" value={name} onChange={(e) => setName(e.target.value)} required />
        <Input className="h-11 text-base" placeholder="Bölge" value={area} onChange={(e) => setArea(e.target.value)} list="areas" />
        <Button className="h-11 px-4" aria-label="Masa ekle">
          <Plus /> <span className="hidden sm:inline">Ekle</span>
        </Button>
      </form>
      <datalist id="areas">
        {areas.map((a) => (
          <option key={a} value={a} />
        ))}
      </datalist>

      <div className="divide-y">
        {tables.data?.map((table) => <TableRow key={table.id} table={table} />)}
      </div>
    </Card>
  )
}

function TableRow({ table }: { table: Table }) {
  const save = useSaveMutation(keys.tables)

  function update(changes: Partial<Table>) {
    const next = { ...table, ...changes }
    save.mutate(() => api.put(`/tables/${table.id}`, { name: next.name, area: next.area || null, sortOrder: next.sortOrder }))
  }

  return (
    <div className="flex items-center gap-2 p-3">
      <Input
        className="h-11 text-base"
        defaultValue={table.name}
        aria-label="Masa adı"
        onKeyDown={blurOnEnter}
        onBlur={(e) => e.target.value.trim() && e.target.value !== table.name && update({ name: e.target.value })}
      />
      <Input
        className="h-11 text-base"
        defaultValue={table.area ?? ''}
        placeholder="Bölge"
        aria-label="Bölge"
        list="areas"
        onKeyDown={blurOnEnter}
        onBlur={(e) => e.target.value !== (table.area ?? '') && update({ area: e.target.value })}
      />
      <ConfirmButton
        variant="ghost"
        size="icon-lg"
        confirmLabel="Sil?"
        className="data-[variant=destructive]:w-auto data-[variant=destructive]:px-3"
        onConfirm={() => save.mutate(() => api.delete(`/tables/${table.id}`))}
        aria-label="Masayı sil"
      >
        <Trash2 />
      </ConfirmButton>
    </div>
  )
}


function blurOnEnter(e: KeyboardEvent<HTMLInputElement>) {
  if (e.key === 'Enter') e.currentTarget.blur()
}
