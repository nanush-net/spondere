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
        target: 'https://localhost:9191',
        // The client's certificate is signed by a local authority, so the dev proxy cannot
        // verify it. This applies to the dev server only - the browser still sees the real
        // certificate and validates it against the OS trust store.
        secure: false,
        ws: true,
        changeOrigin: true,
      },
    },
  },
})