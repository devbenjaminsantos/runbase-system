"use client";

import { useRouter } from "next/navigation";
import { useEffect, useState } from "react";
import { AppShell } from "./AppShell";
import { ApiError, getCurrentProfile } from "../lib/api";
import { readSession, subscribeToSessionStorage } from "../lib/session";
import type { UserProfile, UserRole } from "../lib/types";

export function ProtectedPage({
  title,
  subtitle,
  roles,
  children
}: {
  title: string;
  subtitle: string;
  roles: UserRole[];
  children: (user: UserProfile) => React.ReactNode;
}) {
  const router = useRouter();
  const [user, setUser] = useState<UserProfile | null>(null);
  const [status, setStatus] = useState<"loading" | "ready" | "denied" | "error">("loading");
  const [profileRequest, setProfileRequest] = useState(0);
  const allowedRoles = roles.join("|");

  useEffect(() => {
    let active = true;
    const roleSet = new Set(allowedRoles.split("|"));
    const session = readSession();

    if (!session) {
      router.replace("/login");
      return;
    }

    function retryProfile() {
      setUser(null);
      setStatus("loading");
      setProfileRequest((request) => request + 1);
    }

    const unsubscribe = subscribeToSessionStorage(() => {
      if (readSession()?.sessionId !== session.sessionId) {
        retryProfile();
      }
    });

    getCurrentProfile()
      .then((profile) => {
        if (!active) {
          return;
        }

        const currentSession = readSession();

        if (currentSession?.sessionId !== session.sessionId) {
          retryProfile();
          return;
        }

        setUser(profile);
        setStatus(roleSet.has(profile.role) ? "ready" : "denied");
      })
      .catch((error: unknown) => {
        if (!active) {
          return;
        }
        const currentSession = readSession();
        if (currentSession && currentSession.sessionId !== session.sessionId) {
          retryProfile();
        } else if (!currentSession || (error instanceof ApiError && error.status === 401)) {
          router.replace("/login");
        } else {
          setStatus("error");
        }
      });

    return () => {
      active = false;
      unsubscribe();
    };
  }, [allowedRoles, profileRequest, router]);

  if (status === "error") {
    return (
      <div className="state state-error" role="alert">
        <p>Unable to verify your session.</p>
        <button className="button button-secondary" onClick={() => {
          setStatus("loading");
          setProfileRequest((request) => request + 1);
        }} type="button">Try again</button>
      </div>
    );
  }

  if (status === "loading" || !user) {
    return <div className="state" role="status">Loading</div>;
  }

  if (status === "denied") {
    return (
      <AppShell title="Access denied" subtitle="RunBase" user={user}>
        <div className="state state-error">Permission denied</div>
      </AppShell>
    );
  }

  return (
    <AppShell title={title} subtitle={subtitle} user={user}>
      {children(user)}
    </AppShell>
  );
}
