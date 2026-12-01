import type { AuthTokenResponse, Session } from "./types";

const storageKey = "runbase.session";

export function readSession(): Session | null {
  if (typeof window === "undefined") {
    return null;
  }

  const raw = window.localStorage.getItem(storageKey);

  if (!raw) {
    return null;
  }

  try {
    const session = JSON.parse(raw) as Partial<Session> | null;
    if (typeof session?.accessToken !== "string" || typeof session.refreshToken !== "string" ||
      typeof session.expiresAtUtc !== "string" || typeof session.user?.id !== "string") {
      clearSession();
      return null;
    }

    if (typeof session.sessionId !== "string" || !session.sessionId) {
      return writeSession(session as AuthTokenResponse);
    }

    return session as Session;
  } catch {
    window.localStorage.removeItem(storageKey);
    return null;
  }
}

export function writeSession(session: AuthTokenResponse, sessionId = window.crypto.randomUUID()): Session {
  const stored = { ...session, sessionId };
  window.localStorage.setItem(storageKey, JSON.stringify(stored));
  return stored;
}

export function clearSession(): void {
  window.localStorage.removeItem(storageKey);
}

export function subscribeToSessionStorage(listener: () => void): () => void {
  function onStorage(event: StorageEvent) {
    if (event.key === storageKey || event.key === null) {
      listener();
    }
  }

  window.addEventListener("storage", onStorage);
  return () => window.removeEventListener("storage", onStorage);
}
