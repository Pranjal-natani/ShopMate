import axios, { AxiosError, type AxiosRequestConfig, type AxiosResponse } from 'axios';
import { env } from '@/config/env';
import { sessionStore } from '@/services/session';
import type { ProblemDetails } from '@/types/api';
import { ApiError, isProblemDetails, messageFromProblem } from '@/utils/errors';
import { fileNameFromDisposition } from '@/utils/download';

type AuthEventHandlers = {
  onUnauthorized: () => void;
  onPasswordChangeRequired: () => void;
};

let handlers: AuthEventHandlers = { onUnauthorized: () => {}, onPasswordChangeRequired: () => {} };

export function registerAuthHandlers(next: AuthEventHandlers): void {
  handlers = next;
}

/** Requests that must not trigger the global "session ended" handling (a wrong password is not an expiry). */
const NO_SESSION_HANDLING = ['/api/auth/login', '/api/auth/change-password'];

export const http = axios.create({
  baseURL: env.apiBaseUrl,
  timeout: env.apiTimeoutMs,
  headers: { Accept: 'application/json' },
});

http.interceptors.request.use((config) => {
  const token = sessionStore.token();
  if (token) {
    config.headers.set('Authorization', `Bearer ${token}`);
  }
  return config;
});

async function readProblem(data: unknown): Promise<ProblemDetails | null> {
  if (data instanceof Blob) {
    // File downloads use responseType "blob"; error bodies then arrive as blobs too.
    try {
      const parsed: unknown = JSON.parse(await data.text());
      return isProblemDetails(parsed) ? parsed : null;
    } catch {
      return null;
    }
  }
  return isProblemDetails(data) ? data : null;
}

http.interceptors.response.use(
  (response) => response,
  async (error: unknown) => {
    if (!(error instanceof AxiosError)) throw error;

    if (!error.response) {
      const message =
        error.code === AxiosError.ECONNABORTED || error.code === AxiosError.ETIMEDOUT
          ? 'The server did not respond in time. Check your connection and try again.'
          : 'Cannot reach the ShopMate server. Check that the backend is running.';
      throw new ApiError(0, message, null);
    }

    const status = error.response.status;
    const problem = await readProblem(error.response.data);
    const apiError = new ApiError(status, messageFromProblem(status, problem), problem);
    const url = error.config?.url ?? '';

    if (status === 401 && !NO_SESSION_HANDLING.some((path) => url.startsWith(path))) {
      handlers.onUnauthorized();
    } else if (apiError.isPasswordChangeRequired) {
      handlers.onPasswordChangeRequired();
    }
    throw apiError;
  },
);

export async function get<T>(url: string, config?: AxiosRequestConfig): Promise<T> {
  const response = await http.get<T>(url, config);
  return response.data;
}

export async function post<T>(url: string, body?: unknown, config?: AxiosRequestConfig): Promise<T> {
  const response = await http.post<T>(url, body, config);
  return response.data;
}

export async function put<T>(url: string, body: unknown): Promise<T> {
  const response = await http.put<T>(url, body);
  return response.data;
}

export async function patch<T>(url: string, body: unknown): Promise<T> {
  const response = await http.patch<T>(url, body);
  return response.data;
}

export interface DownloadedFile {
  blob: Blob;
  fileName: string;
}

/** Downloads a file with the Bearer header (plain links cannot send it). */
export async function download(url: string, params: Record<string, string | undefined>, fallbackName: string): Promise<DownloadedFile> {
  const response: AxiosResponse<Blob> = await http.get(url, { params, responseType: 'blob', timeout: Math.max(env.apiTimeoutMs, 120_000) });
  const disposition = response.headers['content-disposition'] as string | undefined;
  return { blob: response.data, fileName: fileNameFromDisposition(disposition, fallbackName) };
}

export function cleanParams<T extends object>(params: T): Partial<T> {
  return Object.fromEntries(
    Object.entries(params).filter(([, value]) => value !== undefined && value !== null && value !== ''),
  ) as Partial<T>;
}
