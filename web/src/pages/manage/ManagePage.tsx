import { Tabs, TabsContent, TabsList, TabsTrigger } from '@/components/ui/tabs'
import { QrMenuSettings } from '../qr/QrMenuSettings'
import { SiteMenuSettings } from '../qr/SiteMenuSettings'
import { MenuEditor } from './MenuEditor'
import { TablesEditor } from './TablesEditor'

export default function ManagePage() {
  return (
    <Tabs defaultValue="menu" className="mx-auto max-w-5xl gap-4">
      <TabsList className="grid h-11 w-full grid-cols-3 sm:w-[30rem]">
        <TabsTrigger value="menu" className="text-base">
          Menü
        </TabsTrigger>
        <TabsTrigger value="qr" className="text-base">
          QR menü
        </TabsTrigger>
        <TabsTrigger value="tables" className="text-base">
          Masalar
        </TabsTrigger>
      </TabsList>
      <TabsContent value="menu">
        <MenuEditor />
      </TabsContent>
      <TabsContent value="qr" className="max-w-2xl">
        <div className="flex flex-col gap-4">
          <SiteMenuSettings />
          <QrMenuSettings />
        </div>
      </TabsContent>
      <TabsContent value="tables" className="max-w-2xl">
        <TablesEditor />
      </TabsContent>
    </Tabs>
  )
}
