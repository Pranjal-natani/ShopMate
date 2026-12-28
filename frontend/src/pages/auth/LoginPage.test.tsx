// @vitest-environment jsdom
import { act, cleanup, render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Route, Routes, useLocation } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { AuthContext, type AuthContextValue } from '@/contexts/auth-context';
import LoginPage from '@/pages/auth/LoginPage';
import type { Role } from '@/types/api';
import { ApiError } from '@/utils/errors';

function CurrentPath() {
  return <p>Now at {useLocation().pathname}</p>;
}

function auth(role: Role, overrides: Partial<AuthContextValue> = {}): AuthContextValue {
  return {
    status: 'anonymous',
    user: null,
    role: null,
    mustChangePassword: false,
    expiresAt: null,
    sessionEnded: null,
    loggedOut: false,
    login: vi.fn().mockResolvedValue(role),
    logout: vi.fn(),
    changePassword: vi.fn(),
    ...overrides,
  };
}

function renderLogin(value: AuthContextValue, state: unknown = null) {
  render(
    <AuthContext.Provider value={value}>
      <MemoryRouter initialEntries={[{ pathname: '/login', state }]}>
        <Routes>
          <Route path="/login" element={<LoginPage />} />
          <Route path="*" element={<CurrentPath />} />
        </Routes>
      </MemoryRouter>
    </AuthContext.Provider>,
  );
}

async function logInAs(role: Role, state: unknown, overrides: Partial<AuthContextValue> = {}): Promise<void> {
  const user = userEvent.setup();
  renderLogin(auth(role, overrides), state);
  await user.type(screen.getByLabelText('Email'), 'owner@example.com');
  await user.type(screen.getByLabelText('Password'), 'Password123');
  await user.click(screen.getByRole('button', { name: /log in/i }));
}

afterEach(cleanup);

describe('LoginPage redirect after login', () => {
  it('returns to the requested page when it belongs to the signed-in role', async () => {
    await logInAs('SHOPKEEPER', { from: '/shop/sales/7' });
    expect(await screen.findByText('Now at /shop/sales/7')).toBeTruthy();
  });

  it("goes to the role's home page when the requested page belongs to another role", async () => {
    await logInAs('STAFF', { from: '/shop/reports' });
    expect(await screen.findByText('Now at /staff')).toBeTruthy();
  });

  it.each([
    ['no state', null],
    ['a non-string target', { from: 42 }],
    ['an unrelated value', 'oops'],
  ])('ignores %s and goes home', async (_case, state) => {
    await logInAs('CUSTOMER', state);
    expect(await screen.findByText('Now at /me')).toBeTruthy();
  });
});

describe('LoginPage messages', () => {
  it('clears both fields after invalid credentials', async () => {
    await logInAs('STAFF', null, { login: vi.fn().mockRejectedValue(new ApiError(401, 'Unauthorized', null)) });

    expect(await screen.findByText('Invalid email or password.')).toBeTruthy();
    expect((screen.getByLabelText('Email') as HTMLInputElement).value).toBe('');
    expect((screen.getByLabelText('Password') as HTMLInputElement).value).toBe('');
  });

  it('hides the invalid-credentials message after 3 seconds, with no close button', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true });
    try {
      await logInAs('STAFF', null, { login: vi.fn().mockRejectedValue(new ApiError(401, 'Unauthorized', null)) });
      expect(await screen.findByText('Invalid email or password.')).toBeTruthy();
      expect(screen.queryByRole('button', { name: 'Dismiss' })).toBeNull();

      act(() => vi.advanceTimersByTime(2900));
      expect(screen.getByText('Invalid email or password.')).toBeTruthy();
      act(() => vi.advanceTimersByTime(100));

      expect(screen.queryByText('Invalid email or password.')).toBeNull();
    } finally {
      vi.useRealTimers();
    }
  });

  it('hides the logged-out confirmation after 3 seconds, with no close button', () => {
    vi.useFakeTimers();
    try {
      renderLogin(auth('STAFF', { loggedOut: true }));
      expect(screen.getByText('You have been logged out successfully.')).toBeTruthy();
      expect(screen.queryByRole('button', { name: 'Dismiss' })).toBeNull();

      act(() => vi.advanceTimersByTime(3000));

      expect(screen.queryByText('You have been logged out successfully.')).toBeNull();
    } finally {
      vi.useRealTimers();
    }
  });
});