import { useQueryClient } from '@tanstack/react-query';
import { useCallback, useEffect, useMemo, useRef, useState, type ReactNode } from 'react';
import { AuthContext, type AuthContextValue, type AuthStatus, type PasswordChangeResult, type SessionEndReason } from '@/contexts/auth-context';
import { registerAuthHandlers } from '@/services/apiClient';
import { broadcastRevoked, onRevokedElsewhere } from '@/services/authChannel';
import { authService } from '@/services/authService';
import { sessionStore } from '@/services/session';
import type { Role, UserResponse } from '@/types/api';

export function AuthProvider({ children }: { children: ReactNode }) {
  const queryClient = useQueryClient();
  const [status, setStatus] = useState<AuthStatus>(() => (sessionStore.get() ? 'loading' : 'anonymous'));
  const [user, setUser] = useState<UserResponse | null>(null);
  const [role, setRole] = useState<Role | null>(() => sessionStore.get()?.role ?? null);
  const [mustChangePassword, setMustChangePassword] = useState(() => sessionStore.get()?.mustChangePassword ?? false);
  const [expiresAt, setExpiresAt] = useState<string | null>(() => sessionStore.get()?.expiresAt ?? null);
  const [sessionEnded, setSessionEnded] = useState<SessionEndReason | null>(null);
  const [loggedOut, setLoggedOut] = useState(false);
  const expiryTimer = useRef<ReturnType<typeof setTimeout> | null>(null);
  // True while logging in again after a password change, when requests with the revoked token may still return 401.
  const reauthenticating = useRef(false);
  const userRef = useRef<UserResponse | null>(null);
  useEffect(() => {
    userRef.current = user;
  }, [user]);

  const endSession = useCallback(
    (reason: SessionEndReason | null) => {
      if (expiryTimer.current) clearTimeout(expiryTimer.current);
      sessionStore.clear();
      setUser(null);
      setRole(null);
      setMustChangePassword(false);
      setExpiresAt(null);
      setStatus('anonymous');
      setSessionEnded(reason);
      queryClient.clear();
    },
    [queryClient],
  );

  const scheduleExpiry = useCallback(
    (expires: string) => {
      if (expiryTimer.current) clearTimeout(expiryTimer.current);
      const delay = Date.parse(expires) - Date.now();
      // setTimeout overflows above ~24.8 days; tokens last 60 minutes.
      expiryTimer.current = setTimeout(() => endSession('expired'), Math.min(Math.max(delay, 0), 2_000_000_000));
    },
    [endSession],
  );

  // Global API events: a 401 ends the session, PASSWORD_CHANGE_REQUIRED forces the password page.
  useEffect(() => {
    registerAuthHandlers({
      onUnauthorized: () => {
        if (reauthenticating.current) return;
        if (sessionStore.get() || status === 'authenticated') endSession('revoked');
      },
      onPasswordChangeRequired: () => {
        sessionStore.update({ mustChangePassword: true });
        setMustChangePassword(true);
      },
    });
  }, [endSession, status]);

  // Another tab signed this user out (or changed the password): every token of the user is revoked.
  useEffect(
    () =>
      onRevokedElsewhere((userId) => {
        if (userRef.current?.id === userId && !reauthenticating.current) endSession('elsewhere');
      }),
    [endSession],
  );

  // Restore a stored session after a page reload: the server confirms it is still valid.
  useEffect(() => {
    const stored = sessionStore.get();
    if (!stored) return;
    let cancelled = false;
    scheduleExpiry(stored.expiresAt);
    authService
      .me()
      .then((me) => {
        if (cancelled) return;
        setUser(me);
        setRole(me.role);
        setMustChangePassword(me.mustChangePassword);
        sessionStore.update({ mustChangePassword: me.mustChangePassword });
        setStatus('authenticated');
      })
      .catch(() => {
        if (!cancelled) endSession('revoked');
      });
    return () => {
      cancelled = true;
    };
  }, [endSession, scheduleExpiry]);

  useEffect(
    () => () => {
      if (expiryTimer.current) clearTimeout(expiryTimer.current);
    },
    [],
  );

  const login = useCallback(
    async (email: string, password: string): Promise<Role> => {
      queryClient.clear();
      const response = await authService.login({ email: email.trim(), password });
      const stored = sessionStore.save(response);
      try {
        const me = await authService.me();
        setUser(me);
        setRole(me.role);
        setMustChangePassword(me.mustChangePassword);
        setSessionEnded(null);
        setLoggedOut(false);
        setExpiresAt(stored.expiresAt);
        setStatus('authenticated');
        scheduleExpiry(stored.expiresAt);
        return me.role;
      } catch (error) {
        sessionStore.clear();
        throw error;
      }
    },
    [queryClient, scheduleExpiry],
  );

  const logout = useCallback(async () => {
    const userId = userRef.current?.id;
    try {
      await authService.logout();
    } catch {
      // The local session is cleared either way; the token expires on its own.
    }
    if (userId !== undefined) broadcastRevoked(userId);
    endSession(null);
    setLoggedOut(true);
  }, [endSession]);

  const changePassword = useCallback(
    async (currentPassword: string, newPassword: string): Promise<PasswordChangeResult> => {
      const current = userRef.current;
      await authService.changePassword({ currentPassword, newPassword });
      // All tokens are revoked now: tell other tabs, then log in again with the new password.
      if (!current) {
        endSession(null);
        return 'signed-out';
      }
      reauthenticating.current = true;
      broadcastRevoked(current.id);
      try {
        sessionStore.clear();
        await login(current.email, newPassword);
        return 'signed-in';
      } catch {
        endSession(null);
        return 'signed-out';
      } finally {
        reauthenticating.current = false;
      }
    },
    [login, endSession],
  );

  const value = useMemo<AuthContextValue>(
    () => ({ status, user, role, mustChangePassword, expiresAt, sessionEnded, loggedOut, login, logout, changePassword }),
    [status, user, role, mustChangePassword, expiresAt, sessionEnded, loggedOut, login, logout, changePassword],
  );

  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>;
}
