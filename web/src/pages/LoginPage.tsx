import { useMutation, useQuery } from '@tanstack/react-query'
import { ArrowLeft, Delete, UtensilsCrossed } from 'lucide-react'
import { useEffect, useRef, useState, type FormEvent } from 'react'
import { Button } from '@/components/ui/button'
import { Card } from '@/components/ui/card'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'
import { Toaster } from '@/components/ui/sonner'
import { api } from '../api/client'
import type { LoginScreen, User } from '../api/types'
import { ROLE_LABELS } from '../auth-context'

const MAX_PIN = 6

export default function LoginPage({ onLoggedIn }: { onLoggedIn: (user: User) => void }) {
  const screen = useQuery({ queryKey: ['login-screen'], queryFn: () => api.get<LoginScreen>('/auth/users') })
  const [selected, setSelected] = useState<User | null>(null)

  return (
    <div className="flex min-h-dvh flex-col items-center justify-center gap-6 bg-muted/40 p-4">
      <div className="flex items-center gap-2 text-2xl font-semibold">
        <UtensilsCrossed className="size-7 text-primary" /> Restoran
      </div>

      {screen.isError && <p className="text-destructive">Sunucuya bağlanılamadı: {screen.error.message}</p>}

      {screen.data?.needsSetup && <SetupForm onDone={onLoggedIn} />}

      {screen.data && !screen.data.needsSetup && !selected && (
        <Card className="w-full max-w-lg gap-4 p-5">
          <h1 className="text-center text-lg font-medium">Kim giriş yapıyor?</h1>
          <div className="grid grid-cols-2 gap-3 sm:grid-cols-3">
            {screen.data.users.map((user) => (
              <button
                key={user.id}
                onClick={() => setSelected(user)}
                className="flex flex-col items-center gap-2 rounded-xl border bg-card p-4 transition hover:border-primary active:scale-[0.97]"
              >
                <span className="flex size-14 items-center justify-center rounded-full bg-primary/10 text-xl font-semibold text-primary">
                  {initials(user.name)}
                </span>
                <span className="font-medium">{user.name}</span>
                <span className="text-xs text-muted-foreground">{ROLE_LABELS[user.role]}</span>
              </button>
            ))}
          </div>
        </Card>
      )}

      {selected && <PinPad user={selected} onBack={() => setSelected(null)} onDone={onLoggedIn} />}

      <Toaster position="top-center" richColors />
    </div>
  )
}

function PinPad({ user, onBack, onDone }: { user: User; onBack: () => void; onDone: (user: User) => void }) {
  const [pin, setPin] = useState('')
  const login = useMutation({
    mutationFn: (value: string) => api.post<User>('/auth/login', { userId: user.id, pin: value }),
    onSuccess: onDone,
    onError: () => {
      pinRef.current = ''
      setPin('')
    },
  })

  // Son girilen PIN; hızlı yazıp hemen Enter'a basıldığında ekran güncellenmeden de doğru değer gönderilsin.
  const pinRef = useRef('')
  const update = (next: (p: string) => string) => {
    pinRef.current = next(pinRef.current)
    setPin(pinRef.current)
  }
  const press = (digit: string) => update((p) => (p.length < MAX_PIN ? p + digit : p))
  const erase = () => update((p) => p.slice(0, -1))
  const submitRef = useRef(() => {})
  submitRef.current = () => {
    if (pinRef.current.length >= 4 && !login.isPending) login.mutate(pinRef.current)
  }

  // Fiziksel klavyeyle de girilebilsin (kasa PC'si).
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      if (/^\d$/.test(e.key)) press(e.key)
      else if (e.key === 'Backspace') erase()
      else if (e.key === 'Enter') submitRef.current()
      else if (e.key === 'Escape') onBack()
    }
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
    // press / erase sadece ref ve setState kullanır; her render'da yeniden bağlanmaya gerek yok.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [onBack])

  return (
    <Card className="w-full max-w-xs gap-5 p-5">
      <div className="flex items-center gap-2">
        <Button variant="ghost" size="icon-lg" onClick={onBack} aria-label="Geri">
          <ArrowLeft />
        </Button>
        <div>
          <p className="font-semibold">{user.name}</p>
          <p className="text-xs text-muted-foreground">PIN girin</p>
        </div>
      </div>

      <div className="flex justify-center gap-3" aria-label={`${pin.length} hane girildi`}>
        {Array.from({ length: Math.max(4, pin.length) }, (_, i) => (
          <span key={i} className={`size-3.5 rounded-full border-2 border-primary ${i < pin.length ? 'bg-primary' : ''}`} />
        ))}
      </div>

      <div className="grid grid-cols-3 gap-2">
        {['1', '2', '3', '4', '5', '6', '7', '8', '9'].map((d) => (
          <Button key={d} variant="outline" className="h-16 text-2xl font-medium" onClick={() => press(d)}>
            {d}
          </Button>
        ))}
        <Button variant="ghost" className="h-16" onClick={erase} aria-label="Sil">
          <Delete className="size-6" />
        </Button>
        <Button variant="outline" className="h-16 text-2xl font-medium" onClick={() => press('0')}>
          0
        </Button>
        <Button className="h-16 text-base" onClick={() => submitRef.current()} disabled={pin.length < 4 || login.isPending}>
          Giriş
        </Button>
      </div>
    </Card>
  )
}

/** Hiç kullanıcı yokken: ilk yönetici hesabı. */
function SetupForm({ onDone }: { onDone: (user: User) => void }) {
  const [name, setName] = useState('')
  const [pin, setPin] = useState('')
  const setup = useMutation({ mutationFn: () => api.post<User>('/auth/setup', { name, pin }), onSuccess: onDone })

  function submit(e: FormEvent) {
    e.preventDefault()
    setup.mutate()
  }

  return (
    <Card className="w-full max-w-sm gap-4 p-5">
      <div>
        <h1 className="text-lg font-semibold">İlk kurulum</h1>
        <p className="text-sm text-muted-foreground">Yönetici hesabını oluşturun. Diğer çalışanları sonra Ayarlar'dan eklersiniz.</p>
      </div>
      <form className="flex flex-col gap-3" onSubmit={submit}>
        <div className="flex flex-col gap-1.5">
          <Label htmlFor="setup-name">Adınız</Label>
          <Input id="setup-name" className="h-11" value={name} onChange={(e) => setName(e.target.value)} required />
        </div>
        <div className="flex flex-col gap-1.5">
          <Label htmlFor="setup-pin">PIN (4-6 rakam)</Label>
          <Input
            id="setup-pin"
            className="h-11 tracking-widest"
            inputMode="numeric"
            type="password"
            pattern="\d{4,6}"
            value={pin}
            onChange={(e) => setPin(e.target.value.replace(/\D/g, '').slice(0, MAX_PIN))}
            required
          />
        </div>
        <Button className="h-11" disabled={setup.isPending}>
          Kurulumu tamamla
        </Button>
      </form>
    </Card>
  )
}

const initials = (name: string) =>
  name
    .split(/\s+/)
    .map((p) => p[0])
    .join('')
    .slice(0, 2)
    .toLocaleUpperCase('tr')
