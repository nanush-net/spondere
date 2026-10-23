import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

// https://vite.dev/config/
export default defineConfig({
  plugins: [react()],
  build: {
    // Output into the repo-level artifacts/ tree (git-ignored build output),
    // not into src/. The ASP.NET Core host points its web root here.
    // Nothing hand-placed lives here - everything comes from Vite -
    // so emptyOutDir is safe.
    outDir: '../../artifacts/wwwroot',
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