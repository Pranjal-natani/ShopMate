import type { ProblemDetails } from '@/types/api';

export const PASSWORD_CHANGE_REQUIRED = 'PASSWORD_CHANGE_REQUIRED';
const SHOP_NOT_INITIALIZED = 'shop has not been initialized';

/** Error raised for every failed API call; carries the backend ProblemDetails when present. */
export class ApiError extends Error {
  readonly status: number;
  readonly problem: ProblemDetails | null;

  constructor(status: number, message: string, problem: ProblemDetails | null) {
    super(message);
    this.name = 'ApiError';
    this.status = status;
    this.problem = problem;
  }

  get code(): string | undefined {
    return this.problem?.code;
  }

  get traceId(): string | undefined {
    return this.problem?.traceId;
  }

  /** Field name -> messages from ASP.NET Core validation responses. */
  get fieldErrors(): Record<string, string[]> {
    return this.problem?.errors ?? {};
  }

  get isPasswordChangeRequired(): boolean {
    return this.status === 403 && this.code === PASSWORD_CHANGE_REQUIRED;
  }

  get isShopNotInitialized(): boolean {
    return this.status === 409 && (this.problem?.detail ?? '').toLowerCase().includes(SHOP_NOT_INITIALIZED);
  }
}

export function isProblemDetails(value: unknown): value is ProblemDetails {
  return typeof value === 'object' && value !== null && ('title' in value || 'detail' in value || 'status' in value);
}

const STATUS_MESSAGES: Record<number, string> = {
  400: 'The request was not valid.',
  401: 'Your session has ended. Please log in again.',
  403: 'You do not have permission to do this.',
  404: 'The requested record was not found.',
  409: 'The data was changed by another request. Reload and try again.',
  413: 'The request is too large.',
  500: 'Something went wrong on the server.',
  503: 'The service is unavailable. Try again shortly.',
};

/** The most useful human-readable message: validation messages, then detail, then title. */
export function messageFromProblem(status: number, problem: ProblemDetails | null): string {
  if (problem?.errors) {
    const messages = Object.values(problem.errors).flat().filter(Boolean);
    if (messages.length > 0) return messages.join(' ');
  }
  if (problem?.detail) return problem.detail;
  if (problem?.title && status !== 500) return problem.title;
  return STATUS_MESSAGES[status] ?? `Request failed (${status}).`;
}

/** Message for any thrown value, suitable for toasts and error states. */
export function errorMessage(error: unknown): string {
  if (error instanceof ApiError) {
    return error.traceId && error.status >= 500 ? `${error.message} (reference ${error.traceId})` : error.message;
  }
  if (error instanceof Error && error.message) return error.message;
  return 'Something went wrong.';
}
