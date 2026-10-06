import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

// https://vite.dev/config/
export default defineConfig({
  plugins: [react()],
  build: {
    // Output directly into the ASP.NET Core host's wwwroot.
    // wwwroot has no hand-placed files - everything comes from Vite -
    // so emptyOutDir is safe.
    outDir: '../Spondere.Client/wwwroot',
    emptyOutDir: true,
  },
  server: {
    proxy: {
      '/hubs': {
        target: 'http://localhost:9191',
        ws: true,
        changeOrigin: true,
      },
    },
  },
})