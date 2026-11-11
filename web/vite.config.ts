import path from 'node:path'
import tailwindcss from '@tailwindcss/vite'
import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

export default defineConfig({
  plugins: [react(), tailwindcss()],
  resolve: {
    alias: { '@': path.resolve(import.meta.dirname, './src') },
  },
  server: {
    host: true, // aynı ağdaki tabletten de denenebilsin
    // API ve ürün görselleri backend'den gelir.
    proxy: { '/api': 'http://localhost:5255', '/images': 'http://localhost:5255' },
  },
  build: {
    // Üretimde arayüzü API servis eder; tek program çalışır.
    outDir: '../src/Restoran.Api/wwwroot',
    emptyOutDir: true,
  },
})
