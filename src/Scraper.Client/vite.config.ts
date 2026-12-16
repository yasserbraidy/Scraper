import { defineConfig } from 'vitest/config';
import { loadEnv } from 'vite';
import react from '@vitejs/plugin-react';

export default defineConfig(({ mode }) => {
  // Dev proxy target; set API_PROXY_TARGET (e.g. http://localhost:8080 for the docker compose api) to override.
  const env = loadEnv(mode, '.', '');
  return {
    plugins: [react()],
    build: { outDir: 'build', emptyOutDir: true },
    server: {
      port: 5273,
      proxy: { '/api': { target: env.API_PROXY_TARGET || 'http://localhost:5080', changeOrigin: true } },
    },
    test: { environment: 'jsdom' },
  };
});
