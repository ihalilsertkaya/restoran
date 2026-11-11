import { MutationCache, QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import { BrowserRouter } from 'react-router'
import { toast } from 'sonner'
import App from './App'
import './index.css'

const queryClient = new QueryClient({
  // Tüm kayıt işlemlerindeki hatalar tek yerden bildirim olarak gösterilir.
  mutationCache: new MutationCache({ onError: (error) => toast.error(error.message) }),
  defaultOptions: { queries: { retry: 1 } },
})

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <QueryClientProvider client={queryClient}>
      <BrowserRouter>
        <App />
      </BrowserRouter>
    </QueryClientProvider>
  </StrictMode>,
)
