import { defineConfig } from 'vite'
import react from '@vitejs/plugin-react'

export default defineConfig({
  plugins: [react()],
  build: {
    rollupOptions: {
      output: {
        // Keep vendor chunking automatic. Recharts and its d3/victory helpers
        // have interdependent ESM modules; forcing only recharts into a
        // separate charts-vendor chunk can produce a production-only blank page
        // with "TypeError: t is not a function" in the minified chart bundle.
        manualChunks: undefined
      }
    }
  },
  server: {
    port: 5173
  }
})
