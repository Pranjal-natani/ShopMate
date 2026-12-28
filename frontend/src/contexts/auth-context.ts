import { createContext, useContext } from 'react';
import type { Role, UserResponse } from '@/types/api';

export type AuthStatus = 'loading' | 'anonymous' | 'authenticated';

/** Why the last session ended without the user logging out in this tab. */
export type SessionEndReason = 'expired' | 'revoked' | 'elsewhere';

/** Result of a password change: logged in again with the new password, or logged out (log in manually). */
export type PasswordChangeResult = 'signed-in' | 'signed-out';

export interface AuthContextValue {
  status: AuthStatus;
  user: UserResponse | null;
  role: Role | null;
  mustChangePassword: boolean;
  /** UTC expiry of the current token (ISO 8601), null when logged out. */
  expiresAt: string | null;
  /** Set when the session ended on its own; cleared on the next login. */
  sessionEnded: SessionEndReason | null;
  /** True right after the user chose to log out; cleared on the next login. */
  loggedOut: boolean;
  login: (email: string, password: string) => Promise<Role>;
  logout: () => Promise<void>;
  /** Changes the password, then logs in again with the new one (the backend revokes all tokens). */
  changePassword: (currentPassword: string, newPassword: string) => Promise<PasswordChangeResult>;
}

export const AuthContext = createContext<AuthContextValue | null>(null);

export function useAuth(): AuthContextValue {
  const value = useContext(AuthContext);
  if (!value) throw new Error('useAuth must be used inside AuthProvider.');
  return value;
}

export const HOME_BY_ROLE: Record<Role, string> = {
  ADMIN: '/admin',
  SHOPKEEPER: '/shop',
  STAFF: '/staff',
  CUSTOMER: '/me',
};

export const ROLE_LABELS: Record<Role, string> = {
  ADMIN: 'Administrator',
  SHOPKEEPER: 'Shopkeeper',
  STAFF: 'Staff',
  CUSTOMER: 'Customer',
};

export const LOGGED_OUT_MESSAGE = 'You have been logged out successfully.';

export const SESSION_END_MESSAGES: Record<SessionEndReason, { title: string; detail: string }> = {
  expired: { title: 'Your session has expired', detail: 'Please log in again to continue.' },
  revoked: { title: 'Your session has ended', detail: 'Please log in again to continue.' },
  elsewhere: { title: 'You were logged out in another tab', detail: 'Please log in again to continue.' },
};
