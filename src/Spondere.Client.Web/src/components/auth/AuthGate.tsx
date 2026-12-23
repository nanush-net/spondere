import { useCallback, useEffect, useState, type ReactElement } from "react";
import { App } from "../shell/App";
import { Login } from "./Login";
import { Onboarding } from "./Onboarding";
import { Pairing } from "./Pairing";
import { useAuthStore } from "../../store/authStore";

// The auth gate. Renders the sign-in surface until the browser holds a live
// session token, then renders the app. It wraps App rather than living inside
// it, because HubProvider starts both hub connections on mount - starting them
// without a token would open two connections the client process rejects.
//
// Pairing comes first when the client needs it. A client that has not trusted
// its server cannot sign in at all: the certificate check fails before any auth
// route is reached, so a sign-in form there would only produce a confusing error.
//
// The signed-in state carries the client's version, read from the status
// response that every path into the shell already goes through. Holding it with
// the state makes a signed-in shell without a version unrepresentable.
type GateState =
  | { kind: "checking" }
  | { kind: "onboarding" }
  | { kind: "login" }
  | { kind: "signed-in"; appVersion: string };

export function AuthGate(): ReactElement {
  const sessionToken = useAuthStore((s) => s.sessionToken);
  const clearSessionToken = useAuthStore((s) => s.clearSessionToken);
  const setRole = useAuthStore((s) => s.setRole);
  const [state, setState] = useState<GateState>({ kind: "checking" });
  const [paired, setPaired] = useState<boolean | null>(null);

  // Whether this client trusts its server. Asked once on mount, and again
  // whenever pairing completes, because that is the only thing that can change
  // the answer while this screen is on the page.
  useEffect(() => {
    if (paired !== null) return;

    let cancelled = false;

    async function checkPairing() {
      try {
        const response = await fetch("/auth/pair/status");
        const body = (await response.json()) as { paired: boolean };
        if (!cancelled) setPaired(body.paired);
      } catch {
        // A client that cannot answer is treated as paired: the status call
        // that follows reports the real problem, and a pairing screen would be
        // the wrong advice for a client process that is simply not running.
        if (!cancelled) setPaired(true);
      }
    }

    void checkPairing();

    return () => {
      cancelled = true;
    };
  }, [paired]);

  // Resolve the sign-in surface once pairing is known. Re-runs when the token
  // changes, so signing out returns to the form rather than to a stale shell.
  useEffect(() => {
    if (paired !== true) return;

    let cancelled = false;

    async function resolveState() {
      try {
        const response = await fetch("/auth/status", {
          headers: sessionToken ? { Authorization: `Bearer ${sessionToken}` } : {},
        });

        const body = (await response.json()) as {
          onboarded: boolean;
          sessionValid: boolean;
          appVersion: string;
          role?: string | null;
        };

        if (cancelled) return;

        if (body.sessionValid) {
          setRole(body.role === "admin" || body.role === "user" ? body.role : null);
          setState({ kind: "signed-in", appVersion: body.appVersion });
          return;
        }

        if (sessionToken) clearSessionToken();
        setState({ kind: body.onboarded ? "login" : "onboarding" });
      } catch {
        // The client process is unreachable; the sign-in screen is the honest
        // surface, and submitting it reports the connection failure.
        if (!cancelled) setState({ kind: "login" });
      }
    }

    void resolveState();

    return () => {
      cancelled = true;
    };
  }, [paired, sessionToken, clearSessionToken, setRole]);

  // Pairing succeeded. The pin exists now, so the sign-in surface is one call
  // away; no reload, and the user sees the form rather than a blank gate.
  const onPaired = useCallback(() => {
    setState({ kind: "checking" });
    setPaired(true);
  }, []);

  if (paired === null) return <div className="auth-gate" />;
  if (paired === false) return <Pairing onPaired={onPaired} />;
  if (state.kind === "checking") return <div className="auth-gate" />;
  if (state.kind === "onboarding") return <Onboarding />;
  if (state.kind === "login") return <Login />;

  return <App appVersion={state.appVersion} />;
}
