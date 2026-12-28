/**
 * Tells other tabs of this browser that a user's tokens were revoked (logout or password change). The backend
 * already rejects those tokens; this lets the other tabs leave at once instead of at their next request.
 * Each tab keeps its own session (sessionStorage), so only tabs logged in as the same user react.
 *
 * Every message carries the id of the tab that sent it. A BroadcastChannel also delivers messages to other
 * channel objects in the sender's own tab, so a tab must ignore its own messages; otherwise a normal logout
 * would look like "logged out in another tab".
 */
export interface AuthBroadcast {
  type: 'revoked';
  userId: number;
  from: string;
}

const CHANNEL = 'shopmate-auth';

function createTabId(): string {
  if (typeof crypto !== 'undefined' && typeof crypto.randomUUID === 'function') return crypto.randomUUID();
  return `${Date.now()}-${Math.random().toString(36).slice(2)}`;
}

/** Unique per page load (per tab). */
export const TAB_ID = createTabId();

export function isAuthBroadcast(value: unknown): value is AuthBroadcast {
  if (typeof value !== 'object' || value === null) return false;
  const message = value as Partial<AuthBroadcast>;
  return message.type === 'revoked' && typeof message.userId === 'number' && typeof message.from === 'string';
}

/** True when the message was sent by another tab for the given user. */
export function shouldEndSession(message: unknown, currentUserId: number | undefined, ownTabId: string = TAB_ID): boolean {
  return isAuthBroadcast(message) && message.from !== ownTabId && currentUserId !== undefined && message.userId === currentUserId;
}

export function broadcastRevoked(userId: number): void {
  if (typeof BroadcastChannel === 'undefined') return;
  const channel = new BroadcastChannel(CHANNEL);
  channel.postMessage({ type: 'revoked', userId, from: TAB_ID } satisfies AuthBroadcast);
  channel.close();
}

export function onRevokedElsewhere(handler: (userId: number) => void): () => void {
  if (typeof BroadcastChannel === 'undefined') return () => {};
  const channel = new BroadcastChannel(CHANNEL);
  channel.onmessage = (event: MessageEvent<unknown>) => {
    if (isAuthBroadcast(event.data) && event.data.from !== TAB_ID) handler(event.data.userId);
  };
  return () => channel.close();
}
