import { clearSession, readSession, writeSession } from "./session";
import type {
  AuthTokenResponse,
  InitialAccountInput,
  InitialSetupStatus,
  Session,
  UserProfile
} from "./types";

const apiBaseUrl = process.env.NEXT_PUBLIC_API_BASE_URL ?? "http://localhost:5140";
let activeRefresh: { sessionId: string; refreshToken: string; promise: Promise<void> } | null = null;

export type LogoutResult =
  | { remoteRevocation: "succeeded" }
  | { remoteRevocation: "failed"; status?: number }
  | { remoteRevocation: "not-required" };

export class ApiError extends Error {
  constructor(
    message: string,
    public readonly status: number,
    public readonly fieldErrors: Record<string, string[]> = {},
    public readonly detail?: string
  ) {
    super(message);
  }
}

export function getApiErrorDetails(error: ApiError): string | undefined {
  return Object.values(error.fieldErrors).flat().join(" ") || error.detail;
}

export class SessionChangedError extends Error {
  constructor() {
    super("The current session changed");
  }
}

export async function getInitialSetupStatus(): Promise<InitialSetupStatus> {
  const response = await fetch(`${apiBaseUrl}/api/auth/setup`);

  if (!response.ok) {
    throw await readApiError(response, "Initial setup status failed");
  }

  return response.json() as Promise<InitialSetupStatus>;
}

export async function createInitialAccount(
  input: InitialAccountInput
): Promise<AuthTokenResponse> {
  const response = await fetch(`${apiBaseUrl}/api/auth/setup`, {
    method: "POST",
    headers: {
      "content-type": "application/json"
    },
    body: JSON.stringify(input)
  });

  if (!response.ok) {
    throw await readApiError(response, "Initial account setup failed");
  }

  return response.json() as Promise<AuthTokenResponse>;
}

export async function login(email: string, password: string): Promise<AuthTokenResponse> {
  var response = await fetch(`${apiBaseUrl}/api/auth/login`, {
    method: "POST",
    headers: {
      "content-type": "application/json"
    },
    body: JSON.stringify({ email, password })
  });

  if (!response.ok) {
    throw await readApiError(response, "Login failed");
  }

  return response.json() as Promise<AuthTokenResponse>;
}

export async function logout(): Promise<LogoutResult> {
  var session = readSession();
  clearSession();

  if (!session) {
    return { remoteRevocation: "not-required" };
  }

  try {
    var response = await fetch(`${apiBaseUrl}/api/auth/logout`, {
      method: "POST",
      headers: {
        authorization: `Bearer ${session.accessToken}`,
        "content-type": "application/json"
      },
      body: JSON.stringify({ refreshToken: session.refreshToken })
    });

    return response.ok
      ? { remoteRevocation: "succeeded" }
      : { remoteRevocation: "failed", status: response.status };
  } catch {
    return { remoteRevocation: "failed" };
  }
}

export async function apiFetch<T>(path: string, init: RequestInit = {}): Promise<T> {
  const originalSession = readSession();
  const sessionId = originalSession?.sessionId;
  let response = await fetchWithAccessToken(path, init, originalSession?.accessToken);
  let currentSession = requireCurrentSession(sessionId);

  if (response.status === 401 && currentSession) {
    if (currentSession.accessToken === originalSession?.accessToken) {
      await refreshSessionOnce(currentSession);
    }

    currentSession = requireCurrentSession(sessionId);
    if (currentSession) {
      response = await fetchWithAccessToken(path, init, currentSession.accessToken);
      requireCurrentSession(sessionId);
    }
  }

  if (!response.ok) {
    const error = await readApiError(response, "Request failed");
    requireCurrentSession(sessionId);
    throw error;
  }

  if (response.status === 204) {
    return undefined as T;
  }

  const body = await response.json() as T;
  requireCurrentSession(sessionId);
  return body;
}

async function readApiError(response: Response, message: string): Promise<ApiError> {
  let problem: { errors?: Record<string, unknown>; detail?: unknown } | null = null;
  if (response.headers.get("content-type")?.includes("json")) {
    problem = await response.json().catch(() => null);
  }

  const fieldErrors = Object.fromEntries(Object.entries(problem?.errors ?? {}).flatMap(([field, values]): Array<[string, string[]]> => {
    if (!Array.isArray(values)) {
      return [];
    }
    const messages = values.filter((value): value is string => typeof value === "string");
    return messages.length ? [[field.toLowerCase(), messages]] : [];
  }));
  const detail = typeof problem?.detail === "string" ? problem.detail : undefined;
  return new ApiError(message, response.status, fieldErrors, detail);
}

export async function getCurrentProfile(): Promise<UserProfile> {
  const session = readSession();
  if (!session) {
    throw new ApiError("Authentication required", 401);
  }

  const profile = await apiFetch<UserProfile>("/api/auth/me");
  const currentSession = requireCurrentSession(session.sessionId);
  if (!currentSession || currentSession.user.id !== profile.id) {
    throw new SessionChangedError();
  }

  writeSession({ ...currentSession, user: profile }, session.sessionId);
  return profile;
}

function requireCurrentSession(sessionId: string | undefined): Session | null {
  const session = readSession();
  if (session?.sessionId !== sessionId) {
    throw new SessionChangedError();
  }
  return session;
}

function fetchWithAccessToken(path: string, init: RequestInit, accessToken?: string): Promise<Response> {
  const headers = new Headers(init.headers);
  if (accessToken) {
    headers.set("authorization", `Bearer ${accessToken}`);
  }
  return fetch(`${apiBaseUrl}${path}`, {
    ...init,
    headers
  });
}

function refreshSessionOnce(session: Session): Promise<void> {
  if (activeRefresh?.sessionId === session.sessionId && activeRefresh.refreshToken === session.refreshToken) {
    return activeRefresh.promise;
  }

  const promise = rotateSession(session).finally(() => {
    if (activeRefresh?.promise === promise) {
      activeRefresh = null;
    }
  });

  activeRefresh = { sessionId: session.sessionId, refreshToken: session.refreshToken, promise };
  return promise;
}

async function rotateSession(session: Session): Promise<void> {
  if (navigator.locks) {
    await navigator.locks.request("runbase.session.refresh", () => refreshSession(session));
    return;
  }
  await refreshSession(session);
}

async function refreshSession(session: Session): Promise<void> {
  if (requireCurrentSession(session.sessionId)?.refreshToken !== session.refreshToken) {
    return;
  }

  const response = await fetch(`${apiBaseUrl}/api/auth/refresh`, {
    method: "POST",
    headers: {
      "content-type": "application/json"
    },
    body: JSON.stringify({ refreshToken: session.refreshToken })
  });

  if (!response.ok) {
    if (requireCurrentSession(session.sessionId)?.refreshToken !== session.refreshToken) {
      return;
    }
    if ([401, 403, 404].includes(response.status)) {
      clearSession();
      throw new ApiError("Request failed", 401);
    }
    throw new ApiError("Session refresh unavailable", response.status);
  }

  const nextSession = (await response.json()) as AuthTokenResponse;
  if (requireCurrentSession(session.sessionId)?.refreshToken === session.refreshToken) {
    writeSession(nextSession, session.sessionId);
  }
}
