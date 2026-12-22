import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

// https://vite.dev/config/
export default defineConfig({
  plugins: [react()],
  build: {
    // Output into the client project's wwwroot folder. The ASP.NET Core SDK
    // includes wwwroot in publish output automatically, so no custom web root
    // path is needed in Program.cs for either dev or published binaries.
    outDir: '../Spondere.Client/wwwroot',
    emptyOutDir: true,
  },
  server: {
    proxy: {
      '/hubs': {
        target: 'http://localhost:10091',
        ws: true,
        changeOrigin: true,
      },
      '/auth': {
        target: 'http://localhost:10091',
        changeOrigin: true,
      },
      '/user-themes': {
        target: 'http://localhost:10091',
        changeOrigin: true,
      },
    },
  },
})