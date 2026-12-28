// @vitest-environment jsdom
import { cleanup, renderHook } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { useIdempotencyKeys } from '@/hooks/useIdempotencyKeys';

const created = vi.hoisted(() => ({ count: 0 }));

// Counts constructions, so the test fails if a manager is built on every render (useRef(new ...)).
vi.mock('@/utils/idempotency', async (importOriginal) => {
  const actual = await importOriginal<typeof import('@/utils/idempotency')>();
  class CountingManager extends actual.IdempotencyKeyManager {
    constructor() {
      super();
      created.count++;
    }
  }
  return { ...actual, IdempotencyKeyManager: CountingManager };
});

beforeEach(() => {
  created.count = 0;
});

afterEach(cleanup);

describe('useIdempotencyKeys', () => {
  it('creates one manager per component and keeps it across re-renders', () => {
    const { result, rerender } = renderHook(() => useIdempotencyKeys());
    const first = result.current;

    rerender();
    rerender();

    expect(result.current).toBe(first);
    expect(created.count).toBe(1);
  });

  it('keeps the key and its pinned state across re-renders', () => {
    const { result, rerender } = renderHook(() => useIdempotencyKeys());
    const request = { customerId: 1, amount: 100 };
    const key = result.current.keyFor(request);
    result.current.failed(new TypeError('Failed to fetch'));

    rerender();

    expect(result.current.isPinned).toBe(true);
    expect(result.current.keyFor({ customerId: 1, amount: 150 })).toBe(key);
  });

  it('gives each form its own manager', () => {
    const first = renderHook(() => useIdempotencyKeys());
    const second = renderHook(() => useIdempotencyKeys());

    expect(second.result.current).not.toBe(first.result.current);
    expect(created.count).toBe(2);
  });

  it('starts with a fresh manager after the form is mounted again', () => {
    const first = renderHook(() => useIdempotencyKeys());
    const oldKeys = first.result.current;
    const oldKey = oldKeys.keyFor({ customerId: 1 });
    first.unmount();

    const remounted = renderHook(() => useIdempotencyKeys());

    expect(remounted.result.current).not.toBe(oldKeys);
    expect(remounted.result.current.keyFor({ customerId: 1 })).not.toBe(oldKey);
  });
});
