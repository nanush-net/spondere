import { useEffect, useState, type ReactElement } from "react";
import { App } from "../shell/App";
import { Login } from "./Login";
import { Onboarding } from "./Onboarding";
import { useAuthStore } from "../../store/authStore";

// The auth gate. Renders the sign-in surface until the browser holds a live
// session token, then renders the app. It wraps App rather than living inside
// it, because HubProvider starts both hub connections on mount - starting them
// without a token would open two connections the client process rejects.
type GateState = "checking" | "onboarding" | "login" | "signed-in";

export function AuthGate(): ReactElement {
  const sessionToken = useAuthStore((s) => s.sessionToken);
  const clearSessionToken = useAuthStore((s) => s.clearSessionToken);
  const [state, setState] = useState<GateState>("checking");

  // The stored token outlives the page but not the client process: sessions live
  // in the client's memory, so a token from a previous client run is dead. One
  // status call answers both questions - has onboarding happened, and is this
  // token still live - so the gate never renders the shell on a dead token.
  useEffect(() => {
    let cancelled = false;

    async function check() {
      try {
        const response = await fetch("/auth/status", {
          headers: sessionToken ? { Authorization: `Bearer ${sessionToken}` } : {},
        });

        const body = (await response.json()) as {
          onboarded: boolean;
          sessionValid: boolean;
        };

        if (cancelled) return;

        if (body.sessionValid) {
          setState("signed-in");
          return;
        }

        if (sessionToken) clearSessionToken();
        setState(body.onboarded ? "login" : "onboarding");
      } catch {
        // The client process is unreachable; the sign-in screen is the honest
        // surface, and submitting it reports the connection failure.
        if (!cancelled) setState("login");
      }
    }

    void check();

    return () => {
      cancelled = true;
    };
  }, [sessionToken, clearSessionToken]);

  if (state === "checking") return <div className="auth-gate" />;
  if (state === "onboarding") return <Onboarding />;
  if (state === "login") return <Login />;

  return <App />;
}
