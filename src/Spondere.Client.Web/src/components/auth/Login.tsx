import { useState, type FormEvent } from "react";
import { useAuthStore } from "../../store/authStore";
import { AuthBrand } from "./AuthBrand";

// Sign-in for a user that already exists. Two fields: the email is the login
// identifier, the password unlocks both the server session and this client's
// own secret store.
export function Login() {
  const setSessionToken = useAuthStore((s) => s.setSessionToken);

  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [pending, setPending] = useState(false);

  async function submit(event: FormEvent) {
    event.preventDefault();
    setPending(true);
    setError(null);

    try {
      const response = await fetch("/auth/login", {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ email, password }),
      });

      if (!response.ok) {
        setError(
          response.status === 429
            ? "Too many attempts. Wait a moment and try again."
            : "Wrong email or password.",
        );
        return;
      }

      const body = (await response.json()) as { sessionToken: string };
      setSessionToken(body.sessionToken);
    } finally {
      setPending(false);
    }
  }

  return (
    <div className="auth-gate">
      <AuthBrand />
      <form className="auth-card" onSubmit={submit}>
        <div>
          <div className="auth-card-title">Login</div>
          <div className="auth-card-subtitle">Sign in to continue.</div>
        </div>

        <label className="auth-field">
          <span className="auth-field-label">Email</span>
          <input
            type="email"
            value={email}
            onChange={(e) => setEmail(e.target.value)}
            autoComplete="email"
            required
          />
        </label>

        <label className="auth-field">
          <span className="auth-field-label">Password</span>
          <input
            type="password"
            value={password}
            onChange={(e) => setPassword(e.target.value)}
            autoComplete="current-password"
            required
          />
        </label>

        {error && <div className="auth-error">{error}</div>}

        <button className="auth-submit" type="submit" disabled={pending}>
          {pending ? "Signing in..." : "Sign in"}
        </button>
      </form>
    </div>
  );
}
