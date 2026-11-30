import { defineConfig } from 'vitest/config';
import react from '@vitejs/plugin-react';

export default defineConfig({
  plugins: [react()],
  build: { outDir: 'build', emptyOutDir: true },
  server: {
    port: 5273,
    proxy: { '/api': { target: 'http://localhost:5080', changeOrigin: true } },
  },
  test: { environment: 'jsdom' },
});
