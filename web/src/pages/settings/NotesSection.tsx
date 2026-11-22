import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Plus, X } from 'lucide-react'
import { useState, type FormEvent } from 'react'
import { toast } from 'sonner'
import { Button } from '@/components/ui/button'
import { Card } from '@/components/ui/card'
import { Input } from '@/components/ui/input'
import { api } from '../../api/client'
import { keys, useQuickNotes } from '../../api/queries'

const MAX_NOTES = 30

export default function NotesSection() {
  const notes = useQuickNotes()
  if (!notes.data) return null
  return <NotesForm initial={notes.data} />
}

/** Garsonun not penceresinde tek dokunuşla seçtiği hazır notlar. */
function NotesForm({ initial }: { initial: string[] }) {
  const queryClient = useQueryClient()
  const [notes, setNotes] = useState(initial)
  const [draft, setDraft] = useState('')

  const save = useMutation({
    mutationFn: () => api.put<string[]>('/settings/quick-notes', { notes }),
    onSuccess: (saved) => {
      queryClient.setQueryData(keys.quickNotes, saved)
      setNotes(saved)
      toast.success('Hazır notlar kaydedildi')
    },
  })

  function add(e: FormEvent) {
    e.preventDefault()
    const text = draft.trim()
    if (!text || notes.some((n) => n.toLocaleLowerCase('tr') === text.toLocaleLowerCase('tr'))) return setDraft('')
    setNotes([...notes, text])
    setDraft('')
  }

  return (
    <div className="flex flex-col gap-4">
      <Card className="gap-4 p-5">
        <div>
          <h2 className="font-semibold">Sık kullanılan notlar</h2>
          <p className="text-sm text-muted-foreground">Garson, ürüne not yazarken bu butonlara dokunarak seçer (ör. “Soğansız”).</p>
        </div>

        <div className="flex flex-wrap gap-2">
          {notes.map((note) => (
            <span key={note} className="flex items-center gap-1 rounded-full border bg-muted/50 py-1 pr-1 pl-4">
              {note}
              <Button type="button" variant="ghost" size="icon" className="size-8 rounded-full" onClick={() => setNotes(notes.filter((n) => n !== note))} aria-label={`${note} notunu sil`}>
                <X />
              </Button>
            </span>
          ))}
          {notes.length === 0 && <p className="text-sm text-muted-foreground">Hazır not yok. Garson sadece kendi yazdığı notu kullanır.</p>}
        </div>

        <form className="flex gap-2" onSubmit={add}>
          <Input
            className="h-12 flex-1 text-base"
            placeholder="Yeni not (ör. Bol limon)"
            maxLength={40}
            value={draft}
            onChange={(e) => setDraft(e.target.value)}
            disabled={notes.length >= MAX_NOTES}
          />
          <Button className="h-12 px-4" disabled={!draft.trim() || notes.length >= MAX_NOTES}>
            <Plus /> Ekle
          </Button>
        </form>
      </Card>

      <Button className="h-12 text-base" onClick={() => save.mutate()} disabled={save.isPending}>
        Kaydet
      </Button>
    </div>
  )
}
