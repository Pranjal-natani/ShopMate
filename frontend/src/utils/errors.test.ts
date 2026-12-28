import { describe, expect, it } from 'vitest';
import { ApiError, errorMessage, messageFromProblem } from '@/utils/errors';

describe('messageFromProblem', () => {
  it('prefers validation messages, then detail, then title', () => {
    expect(messageFromProblem(400, { title: 'Bad', errors: { Email: ['Email is required.'] } })).toBe('Email is required.');
    expect(messageFromProblem(400, { title: 'Bad Request', detail: 'The sale total exceeds the available credit.' })).toBe('The sale total exceeds the available credit.');
    expect(messageFromProblem(403, { title: 'Forbidden' })).toBe('Forbidden');
  });

  it('falls back to a status message', () => {
    expect(messageFromProblem(404, null)).toMatch(/not found/);
    expect(messageFromProblem(500, { title: 'An error occurred' })).toMatch(/server/);
  });
});

describe('ApiError', () => {
  it('recognizes the forced password change', () => {
    const error = new ApiError(403, 'Password change required', { status: 403, code: 'PASSWORD_CHANGE_REQUIRED' });
    expect(error.isPasswordChangeRequired).toBe(true);
    expect(new ApiError(403, 'Forbidden', { status: 403 }).isPasswordChangeRequired).toBe(false);
  });

  it('recognizes the uninitialized shop', () => {
    expect(new ApiError(409, 'x', { detail: 'The shop has not been initialized yet.' }).isShopNotInitialized).toBe(true);
    expect(new ApiError(409, 'x', { detail: 'The account was changed by another request.' }).isShopNotInitialized).toBe(false);
  });

  it('adds the trace id to server error messages', () => {
    const error = new ApiError(500, 'Something went wrong on the server.', { traceId: 'abc-123' });
    expect(errorMessage(error)).toBe('Something went wrong on the server. (reference abc-123)');
    expect(errorMessage(new ApiError(400, 'Invalid', { traceId: 'abc' }))).toBe('Invalid');
  });
});
