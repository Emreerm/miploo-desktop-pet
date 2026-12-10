import { resolve } from 'node:path'
import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

// https://vite.dev/config/
export default defineConfig({
  plugins: [react()],
  build: {
    rollupOptions: {
      // two pages: the site, and the owner's statistics page at /admin/
      input: { main: resolve(import.meta.dirname, 'index.html'), admin: resolve(import.meta.dirname, 'admin/index.html') },
    },
  },
  server: {
    // In development the PHP endpoints run beside Vite: see README, "Statistics".
    proxy: { '/api': 'http://127.0.0.1:8788' },
  },
})
