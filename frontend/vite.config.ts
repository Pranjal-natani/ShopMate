import path from 'node:path';
import tailwindcss from '@tailwindcss/vite';
import react from '@vitejs/plugin-react';
import { defineConfig, loadEnv } from 'vite';

// The backend does not enable CORS. In development the Vite server proxies /api and /health to the
// ASP.NET Core backend, so the browser only talks to one origin.
/**
 * Security headers for serving the production build. `vite preview` sends them so the build is tested under the
 * same policy a production web server should use (see docs/FRONTEND.md). Not applied to the dev server, whose
 * hot-reload client needs inline scripts. Inline style attributes are allowed because Radix and Recharts set
 * element styles at runtime; scripts are limited to the app's own files.
 */
export const SECURITY_HEADERS: Record<string, string> = {
  'Content-Security-Policy': [
    "default-src 'self'",
    "script-src 'self'",
    "style-src 'self' 'unsafe-inline'",
    "img-src 'self' data: blob:",
    "font-src 'self'",
    "connect-src 'self'",
    "object-src 'none'",
    "base-uri 'self'",
    "form-action 'self'",
    "frame-ancestors 'none'",
  ].join('; '),
  'X-Content-Type-Options': 'nosniff',
  'X-Frame-Options': 'DENY',
  'Referrer-Policy': 'strict-origin-when-cross-origin',
  'Permissions-Policy': 'camera=(), microphone=(), geolocation=(), payment=()',
  'Cross-Origin-Opener-Policy': 'same-origin',
};

export default defineConfig(({ mode }) => {
  const env = loadEnv(mode, process.cwd(), '');
  const target = env.VITE_API_PROXY_TARGET || 'http://localhost:5034';

  return {
    plugins: [react(), tailwindcss()],
    resolve: {
      alias: { '@': path.resolve(import.meta.dirname, './src') },
    },
    server: {
      port: 5173,
      strictPort: true,
      proxy: {
        '/api': { target, changeOrigin: false },
        '/health': { target, changeOrigin: false },
      },
    },
    preview: {
      port: 4173,
      headers: SECURITY_HEADERS,
      proxy: {
        '/api': { target, changeOrigin: false },
        '/health': { target, changeOrigin: false },
      },
    },
    test: {
      environment: 'node',
      // Component tests (*.test.tsx) opt into a DOM with a `@vitest-environment jsdom` comment.
      include: ['src/**/*.test.{ts,tsx}'],
    },
  };
});
