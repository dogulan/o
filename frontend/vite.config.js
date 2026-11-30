import { defineConfig } from 'vite'
import react from '@vitejs/plugin-react'
import { viteSingleFile } from 'vite-plugin-singlefile'

const API_TARGET = process.env.VITE_API_PROXY || 'http://127.0.0.1:8000'

export default defineConfig(({ mode }) => {
  // `vite build --mode standalone`: backend'siz, tek HTML dosyası (tarayıcı içi demo motoru)
  if (mode === 'standalone') {
    return {
      plugins: [react(), viteSingleFile()],
      define: { 'import.meta.env.VITE_STANDALONE': JSON.stringify('true') },
      publicDir: false,
      build: { outDir: 'dist-standalone', emptyOutDir: true },
    }
  }
  return {
    plugins: [react()],
    server: { host: true, port: 5173, proxy: { '/api': { target: API_TARGET, changeOrigin: true } } },
    preview: { port: 4173, proxy: { '/api': { target: API_TARGET, changeOrigin: true } } },
  }
})
