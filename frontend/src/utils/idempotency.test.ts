import { describe, expect, it } from 'vitest';
import { ApiError, errorMessage } from '@/utils/errors';
import {
  classifyFailedAttempt,
  IdempotencyKeyManager,
  isKeyReusedConflict,
  isUncertainFailure,
  newIdempotencyKey,
} from '@/utils/idempotency';

describe('newIdempotencyKey', () => {
  it('creates keys accepted by the API (1-100 chars of letters, digits, . _ : -)', () => {
    const key = newIdempotencyKey();
    expect(key).toMatch(/^[A-Za-z0-9._:-]{1,100}$/);
    expect(newIdempotencyKey()).not.toBe(key);
  });
});

describe('IdempotencyKeyManager', () => {
  let counter = 0;
  const manager = () => new IdempotencyKeyManager(() => `key-${++counter}`);

  it('reuses the key when the same request is retried', () => {
    const keys = manager();
    const request = { customerId: 1, items: [{ productId: 2, quantity: 1.5 }] };
    const first = keys.keyFor(request);
    expect(keys.keyFor({ customerId: 1, items: [{ productId: 2, quantity: 1.5 }] })).toBe(first);
  });

  it('uses a new key when the request changes after a failure that saved nothing', () => {
    const keys = manager();
    const first = keys.keyFor({ customerId: 1, amount: 100 });
    keys.failed(new ApiError(400, 'Amount exceeds the outstanding balance.', { status: 400 }));
    expect(keys.isPinned).toBe(false);
    expect(keys.keyFor({ customerId: 1, amount: 150 })).not.toBe(first);
  });

  it('pins the key after an uncertain failure, even when the request changes', () => {
    for (const error of [new ApiError(0, 'Network error', null), new ApiError(503, 'Unavailable', null), new Error('boom')]) {
      const keys = manager();
      const first = keys.keyFor({ customerId: 1, amount: 100 });
      keys.failed(error);
      expect(keys.isPinned).toBe(true);
      expect(keys.keyFor({ customerId: 1, amount: 150 })).toBe(first);
      expect(keys.keyFor({ customerId: 2, amount: 1 })).toBe(first);
    }
  });

  it('starts a new operation after completion, even with an identical request', () => {
    const keys = manager();
    const request = { customerId: 1, amount: 100 };
    const first = keys.keyFor(request);
    keys.failed(new ApiError(0, 'Network error', null));
    keys.complete();
    expect(keys.isPinned).toBe(false);
    expect(keys.keyFor(request)).not.toBe(first);
  });
});

describe('failure classification', () => {
  it('treats missing responses and server errors as uncertain', () => {
    expect(isUncertainFailure(new ApiError(0, 'x', null))).toBe(true);
    expect(isUncertainFailure(new ApiError(500, 'x', null))).toBe(true);
    expect(isUncertainFailure(new ApiError(409, 'x', null))).toBe(false);
    expect(isUncertainFailure(new ApiError(400, 'x', null))).toBe(false);
  });

  it('recognizes the key-reused conflict', () => {
    const detail = 'This Idempotency-Key was already used for a different request. Use a new key for a new transaction.';
    expect(isKeyReusedConflict(new ApiError(409, detail, { status: 409, detail }))).toBe(true);
    expect(isKeyReusedConflict(new ApiError(409, 'x', { status: 409, detail: 'The customer was changed by another request.' }))).toBe(false);
  });
});

describe('classifyFailedAttempt', () => {
  let counter = 0;
  const manager = () => new IdempotencyKeyManager(() => `attempt-${++counter}`);
  const keyReused = () => {
    const detail = 'This Idempotency-Key was already used for a different request. Use a new key for a new transaction.';
    return new ApiError(409, detail, { status: 409, detail });
  };

  it('rejects a validation error without pinning the key, so a corrected request gets a new key', () => {
    const keys = manager();
    const first = keys.keyFor({ customerId: 1, amount: 600 });

    const attempt = classifyFailedAttempt(new ApiError(400, 'The payment exceeds the outstanding balance.', { status: 400 }), keys);

    expect(attempt).toEqual({ kind: 'rejected' });
    expect(keys.isPinned).toBe(false);
    expect(keys.keyFor({ customerId: 1, amount: 500 })).not.toBe(first);
  });

  it('rejects an ordinary conflict (for example a concurrent change) without pinning the key', () => {
    const keys = manager();
    keys.keyFor({ customerId: 1 });
    const conflict = new ApiError(409, 'The customer was changed by another request.', { status: 409, detail: 'The customer was changed by another request.' });

    expect(classifyFailedAttempt(conflict, keys)).toEqual({ kind: 'rejected' });
    expect(keys.isPinned).toBe(false);
  });

  it.each([
    ['no response', new ApiError(0, 'Cannot reach the ShopMate server.', null)],
    ['a server error', new ApiError(500, 'An unexpected error occurred', { status: 500, traceId: 'trace-1' })],
    ['an unexpected exception', new TypeError('Failed to fetch')],
  ])('reports %s as uncertain with its message and pins the key', (_case, error) => {
    const keys = manager();
    const first = keys.keyFor({ customerId: 1, amount: 100 });

    const attempt = classifyFailedAttempt(error, keys);

    expect(attempt).toEqual({ kind: 'uncertain', reason: errorMessage(error), alreadyRecorded: false });
    expect(keys.isPinned).toBe(true);
    expect(keys.keyFor({ customerId: 1, amount: 150 })).toBe(first);
  });

  it('reports a reused key as already recorded, with no reason', () => {
    const keys = manager();
    keys.keyFor({ customerId: 1 });

    expect(classifyFailedAttempt(keyReused(), keys)).toEqual({ kind: 'uncertain', reason: '', alreadyRecorded: true });
  });

  it('reports a reused key as already recorded even while the key is pinned by an earlier uncertain attempt', () => {
    const keys = manager();
    keys.keyFor({ customerId: 1, amount: 100 });
    classifyFailedAttempt(new ApiError(0, 'Network error', null), keys);

    expect(classifyFailedAttempt(keyReused(), keys)).toEqual({ kind: 'uncertain', reason: '', alreadyRecorded: true });
    expect(keys.isPinned).toBe(true);
  });

  it('keeps reporting uncertain while pinned, even when the next attempt is rejected', () => {
    const keys = manager();
    keys.keyFor({ customerId: 1, amount: 100 });
    classifyFailedAttempt(new ApiError(0, 'Network error', null), keys);
    const rejected = new ApiError(400, 'The payment exceeds the outstanding balance.', { status: 400 });

    expect(classifyFailedAttempt(rejected, keys)).toEqual({ kind: 'uncertain', reason: errorMessage(rejected), alreadyRecorded: false });
  });

  it('starts over cleanly after the user completes the operation', () => {
    const keys = manager();
    keys.keyFor({ customerId: 1 });
    classifyFailedAttempt(new ApiError(503, 'Unavailable', null), keys);
    keys.complete();

    expect(classifyFailedAttempt(new ApiError(400, 'Invalid', { status: 400 }), keys)).toEqual({ kind: 'rejected' });
  });
});
