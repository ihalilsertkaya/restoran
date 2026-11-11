import { Tabs, TabsContent, TabsList, TabsTrigger } from '@/components/ui/tabs'
import { MenuEditor } from './MenuEditor'
import { TablesEditor } from './TablesEditor'

export default function ManagePage() {
  return (
    <Tabs defaultValue="menu" className="mx-auto max-w-5xl gap-4">
      <TabsList className="grid h-11 w-full grid-cols-2 sm:w-80">
        <TabsTrigger value="menu" className="text-base">
          Menü
        </TabsTrigger>
        <TabsTrigger value="tables" className="text-base">
          Masalar
        </TabsTrigger>
      </TabsList>
      <TabsContent value="menu">
        <MenuEditor />
      </TabsContent>
      <TabsContent value="tables" className="max-w-2xl">
        <TablesEditor />
      </TabsContent>
    </Tabs>
  )
}
