import { ApiError, errorMessage } from '@/utils/errors';

/** Creates a new Idempotency-Key value (letters, digits and dashes; accepted by the API). */
export function newIdempotencyKey(): string {
  if (typeof crypto !== 'undefined' && typeof crypto.randomUUID === 'function') {
    return crypto.randomUUID();
  }
  const bytes = new Uint8Array(16);
  crypto.getRandomValues(bytes);
  return Array.from(bytes, (b) => b.toString(16).padStart(2, '0')).join('');
}

/**
 * True when a failed request may still have been recorded by the server: no response arrived (network error or
 * timeout) or the server failed (5xx) after possibly committing. 4xx responses mean nothing was saved.
 */
export function isUncertainFailure(error: unknown): boolean {
  if (!(error instanceof ApiError)) return true;
  return error.status === 0 || error.status >= 500;
}

const KEY_REUSED = 'already used for a different request';

/** The server refused the key because it already recorded a different request with it. */
export function isKeyReusedConflict(error: unknown): boolean {
  return error instanceof ApiError && error.status === 409 && (error.problem?.detail ?? '').includes(KEY_REUSED);
}

/**
 * Keeps one Idempotency-Key per intended operation.
 * - Retrying the same request reuses the key, so the server never records it twice.
 * - Changing the request starts a new operation with a new key, unless the previous attempt is uncertain.
 * - After an uncertain failure the key is pinned: every later attempt reuses it, even with a changed request.
 *   If the first attempt was recorded, the server then replays it (same request) or refuses it with 409
 *   (changed request) instead of recording a duplicate.
 */
export class IdempotencyKeyManager {
  private key: string | null = null;
  private fingerprint: string | null = null;
  private pinned = false;
  private readonly createKey: () => string;

  constructor(createKey: () => string = newIdempotencyKey) {
    this.createKey = createKey;
  }

  keyFor(payload: unknown): string {
    const fingerprint = JSON.stringify(payload);
    if (this.key === null || (!this.pinned && this.fingerprint !== fingerprint)) {
      this.key = this.createKey();
      this.fingerprint = fingerprint;
    }
    return this.key;
  }

  /** True while the outcome of an earlier attempt is unknown. */
  get isPinned(): boolean {
    return this.pinned;
  }

  /** Records the outcome of a failed attempt; pins the key when the server may have saved it. */
  failed(error: unknown): void {
    if (isUncertainFailure(error)) this.pinned = true;
  }

  /** Call after the operation succeeded (or the user confirmed it was not recorded); the next request is new. */
  complete(): void {
    this.key = null;
    this.fingerprint = null;
    this.pinned = false;
  }
}

/**
 * A sale or payment attempt that may have been recorded (or an earlier one with the same key was: `alreadyRecorded`).
 * Shown with the uncertain-outcome alert; `reason` is the error message (empty when already recorded).
 */
export interface UncertainOutcome {
  reason: string;
  alreadyRecorded: boolean;
}

/**
 * How a failed sale or payment attempt must be shown: `uncertain` (see {@link UncertainOutcome}), or `rejected`
 * when the server refused the request and saved nothing; the page then shows its own error.
 */
export type FailedAttempt = ({ kind: 'uncertain' } & UncertainOutcome) | { kind: 'rejected' };

/**
 * Records the failed attempt on the key manager (which pins the key when the outcome is unknown) and classifies it.
 * A key the server refused because it already recorded an earlier attempt takes precedence over a pinned key.
 */
export function classifyFailedAttempt(error: unknown, keys: IdempotencyKeyManager): FailedAttempt {
  keys.failed(error);
  if (isKeyReusedConflict(error)) return { kind: 'uncertain', reason: '', alreadyRecorded: true };
  if (keys.isPinned) return { kind: 'uncertain', reason: errorMessage(error), alreadyRecorded: false };
  return { kind: 'rejected' };
}
