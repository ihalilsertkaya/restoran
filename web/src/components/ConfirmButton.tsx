import { useEffect, useState, type ComponentProps } from 'react'
import { Button } from '@/components/ui/button'

type ConfirmButtonProps = Omit<ComponentProps<typeof Button>, 'onClick'> & {
  onConfirm: () => void
  confirmLabel?: string
}

/**
 * Silme / iptal için iki dokunuşlu buton: ilk dokunuşta kırmızı "Emin misin?" olur,
 * 3 sn içinde tekrar dokunulursa işlemi yapar. Ayrı onay penceresi açmaktan hızlı.
 */
export function ConfirmButton({ onConfirm, confirmLabel = 'Emin misin?', children, variant, ...props }: ConfirmButtonProps) {
  const [armed, setArmed] = useState(false)

  useEffect(() => {
    if (!armed) return
    const timer = setTimeout(() => setArmed(false), 3000)
    return () => clearTimeout(timer)
  }, [armed])

  return (
    <Button
      type="button"
      variant={armed ? 'destructive' : variant}
      onClick={() => {
        if (!armed) return setArmed(true)
        setArmed(false)
        onConfirm()
      }}
      {...props}
    >
      {armed ? confirmLabel : children}
    </Button>
  )
}
