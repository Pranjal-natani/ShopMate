import type { LoginResponse, Role } from '@/types/api';

/**
 * The access token is kept in sessionStorage: it survives a page reload but not closing the tab, and it is
 * never written to logs. There is no refresh token; when it expires the user signs in again.
 */
const STORAGE_KEY = 'shopmate.session';

export interface StoredSession {
  accessToken: string;
  expiresAt: string;
  role: Role;
  mustChangePassword: boolean;
}

const ROLES: readonly Role[] = ['ADMIN', 'SHOPKEEPER', 'STAFF', 'CUSTOMER'];

export function parseSession(raw: string | null, now: number = Date.now()): StoredSession | null {
  if (!raw) return null;
  try {
    const value = JSON.parse(raw) as Partial<StoredSession>;
    if (
      typeof value.accessToken !== 'string' ||
      value.accessToken.length === 0 ||
      typeof value.expiresAt !== 'string' ||
      !ROLES.includes(value.role as Role)
    ) {
      return null;
    }
    const expires = Date.parse(value.expiresAt);
    if (!Number.isFinite(expires) || expires <= now) return null;
    return {
      accessToken: value.accessToken,
      expiresAt: value.expiresAt,
      role: value.role as Role,
      mustChangePassword: value.mustChangePassword === true,
    };
  } catch {
    return null;
  }
}

let current: StoredSession | null = parseSession(readStorage());

function readStorage(): string | null {
  try {
    return typeof sessionStorage === 'undefined' ? null : sessionStorage.getItem(STORAGE_KEY);
  } catch {
    return null;
  }
}

export const sessionStore = {
  get(): StoredSession | null {
    if (current && Date.parse(current.expiresAt) <= Date.now()) {
      sessionStore.clear();
    }
    return current;
  },
  token(): string | null {
    return sessionStore.get()?.accessToken ?? null;
  },
  save(login: LoginResponse): StoredSession {
    current = {
      accessToken: login.accessToken,
      expiresAt: login.expiresAt,
      role: login.role,
      mustChangePassword: login.mustChangePassword,
    };
    sessionStorage.setItem(STORAGE_KEY, JSON.stringify(current));
    return current;
  },
  update(changes: Partial<Pick<StoredSession, 'mustChangePassword'>>): void {
    if (!current) return;
    current = { ...current, ...changes };
    sessionStorage.setItem(STORAGE_KEY, JSON.stringify(current));
  },
  clear(): void {
    current = null;
    try {
      sessionStorage.removeItem(STORAGE_KEY);
    } catch {
      // storage unavailable: nothing to clear
    }
  },
};
