import type { ReactNode } from 'react'
import { Dialog, DialogContent, DialogDescription, DialogHeader, DialogTitle } from '@/components/ui/dialog'
import { Drawer, DrawerContent, DrawerDescription, DrawerHeader, DrawerTitle } from '@/components/ui/drawer'
import { useMediaQuery } from '@/format'
import { cn } from '@/lib/utils'

interface ResponsiveDialogProps {
  open: boolean
  onOpenChange: (open: boolean) => void
  title: string
  description?: string
  children: ReactNode
}

/**
 * PC ve tablette ortada pencere, telefonda alttan çekilebilen panel.
 * İçerik pencere her açıldığında yeniden oluşur; form durumları kendiliğinden sıfırlanır.
 */
export function ResponsiveDialog({ open, onOpenChange, title, description, children }: ResponsiveDialogProps) {
  const isPhone = useMediaQuery('(max-width: 639px)')

  if (isPhone) {
    return (
      <Drawer open={open} onOpenChange={onOpenChange}>
        <DrawerContent className="max-h-[92dvh]">
          <DrawerHeader className="text-left">
            <DrawerTitle>{title}</DrawerTitle>
            <DrawerDescription className={cn(!description && 'sr-only')}>{description ?? title}</DrawerDescription>
          </DrawerHeader>
          <div className="pb-safe flex flex-col gap-4 overflow-y-auto px-4">{children}</div>
        </DrawerContent>
      </Drawer>
    )
  }

  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      <DialogContent className="flex max-h-[90dvh] flex-col sm:max-w-md">
        <DialogHeader>
          <DialogTitle>{title}</DialogTitle>
          <DialogDescription className={cn(!description && 'sr-only')}>{description ?? title}</DialogDescription>
        </DialogHeader>
        <div className="-mx-4 flex flex-col gap-4 overflow-y-auto px-4">{children}</div>
      </DialogContent>
    </Dialog>
  )
}

/** Pencerenin altındaki iki büyük buton (Vazgeç / Onayla). */
export function DialogActions({ children }: { children: ReactNode }) {
  return <div className="sticky bottom-0 grid grid-cols-2 gap-2 bg-background pt-2 pb-1">{children}</div>
}
