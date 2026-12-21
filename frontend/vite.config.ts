import path from 'node:path'
import tailwindcss from '@tailwindcss/vite'
import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

// В разработке запросы /api проксируются на бэкенд (тот же origin, CORS не нужен).
// Адрес бэкенда можно переопределить переменной окружения API_PROXY_TARGET (без секретов).
export default defineConfig({
  plugins: [react(), tailwindcss()],
  resolve: { alias: { '@': path.resolve(import.meta.dirname, 'src') } },
  build: {
    rolldownOptions: {
      output: {
        // Крупные библиотеки в отдельных файлах: кэшируются браузером и не раздувают код приложения.
        codeSplitting: {
          groups: [
            { name: 'vendor-react', test: /node_modules[\\/](react|react-dom|react-router|react-router-dom|scheduler)[\\/]/ },
            { name: 'vendor-ui', test: /node_modules[\\/](@base-ui|lucide-react|sonner|class-variance-authority|clsx|tailwind-merge)/ },
            { name: 'vendor-data', test: /node_modules[\\/](@tanstack|axios|zod|react-hook-form|@hookform|date-fns)/ },
          ],
        },
      },
    },
  },
  server: {
    port: 5173,
    proxy: { '/api': { target: process.env.API_PROXY_TARGET ?? 'http://localhost:5080', changeOrigin: true } },
  },
})
