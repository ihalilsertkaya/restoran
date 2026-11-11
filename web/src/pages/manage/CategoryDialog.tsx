import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Trash2 } from 'lucide-react'
import { useState, type FormEvent } from 'react'
import { ConfirmButton } from '@/components/ConfirmButton'
import { DialogActions, ResponsiveDialog } from '@/components/ResponsiveDialog'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'
import { api } from '../../api/client'
import { keys } from '../../api/queries'
import type { Category } from '../../api/types'

interface Props {
  /** null ise yeni kategori. */
  category: Category | null
  open: boolean
  nextSortOrder: number
  onClose: () => void
  onCreated: (id: number) => void
}

export function CategoryDialog({ category, open, nextSortOrder, onClose, onCreated }: Props) {
  return (
    <ResponsiveDialog open={open} onOpenChange={(o) => !o && onClose()} title={category ? 'Kategoriyi düzenle' : 'Yeni kategori'}>
      <CategoryForm category={category} nextSortOrder={nextSortOrder} onClose={onClose} onCreated={onCreated} />
    </ResponsiveDialog>
  )
}

function CategoryForm({ category, nextSortOrder, onClose, onCreated }: Omit<Props, 'open'>) {
  const queryClient = useQueryClient()
  const [name, setName] = useState(category?.name ?? '')
  const done = () => {
    queryClient.invalidateQueries({ queryKey: keys.menu })
    onClose()
  }

  const save = useMutation({
    mutationFn: async () => {
      if (category) {
        await api.put(`/categories/${category.id}`, { name, sortOrder: category.sortOrder })
        return null
      }
      return (await api.post<Category>('/categories', { name, sortOrder: nextSortOrder })).id
    },
    onSuccess: (id) => {
      if (id) onCreated(id)
      done()
    },
  })
  const remove = useMutation({ mutationFn: () => api.delete(`/categories/${category!.id}`), onSuccess: done })

  function submit(e: FormEvent) {
    e.preventDefault()
    save.mutate()
  }

  return (
    <form className="flex flex-col gap-4" onSubmit={submit}>
      <div className="flex flex-col gap-1.5">
        <Label htmlFor="category-name">Kategori adı</Label>
        <Input
          id="category-name"
          className="h-12 text-base"
          placeholder="Ör. Kahvaltılar"
          value={name}
          onChange={(e) => setName(e.target.value)}
          autoFocus
          required
        />
      </div>
      {category && category.products.length > 0 && (
        <p className="text-sm text-muted-foreground">İçinde ürün olan kategori silinemez; önce ürünleri başka kategoriye taşıyın veya silin.</p>
      )}
      <DialogActions>
        {category ? (
          <ConfirmButton
            variant="outline"
            className="h-12 text-base text-destructive"
            confirmLabel="Silinsin mi?"
            onConfirm={() => remove.mutate()}
            disabled={category.products.length > 0}
          >
            <Trash2 /> Sil
          </ConfirmButton>
        ) : (
          <Button type="button" variant="outline" className="h-12 text-base" onClick={onClose}>
            Vazgeç
          </Button>
        )}
        <Button className="h-12 text-base" disabled={save.isPending}>
          Kaydet
        </Button>
      </DialogActions>
    </form>
  )
}
