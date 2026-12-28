function readTimeout(value: string | undefined): number {
  const parsed = Number(value);
  return Number.isFinite(parsed) && parsed > 0 ? parsed : 30_000;
}

export const env = {
  /** Empty means same origin: the dev server proxies /api to the backend. */
  apiBaseUrl: (import.meta.env.VITE_API_BASE_URL as string | undefined)?.replace(/\/+$/, '') ?? '',
  apiTimeoutMs: readTimeout(import.meta.env.VITE_API_TIMEOUT_MS as string | undefined),
} as const;
