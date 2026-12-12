import { useState, type FormEvent } from "react";
import { useAuthStore } from "../../store/authStore";
import { AuthBrand } from "./AuthBrand";

// First-run onboarding: the user sets a username, an email, and a password.
// The client derives the encryption key from the password and the server stores
// the verifier, so this form is the one place the password exists in the
// browser. It is sent once and never kept here.
export function Onboarding() {
  const setSessionToken = useAuthStore((s) => s.setSessionToken);

  const [username, setUsername] = useState("");
  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [pending, setPending] = useState(false);

  async function submit(event: FormEvent) {
    event.preventDefault();
    setPending(true);
    setError(null);

    try {
      const response = await fetch("/auth/onboard", {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ username, email, password }),
      });

      if (!response.ok) {
        setError(
          response.status === 429
            ? "Too many attempts. Wait a moment and try again."
            : "That did not work. Check the details and try again.",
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
          <div className="auth-card-title">Sign-up</div>
          <div className="auth-card-subtitle">
            Set up the account that owns this installation.
          </div>
        </div>

        <label className="auth-field">
          <span className="auth-field-label">Name</span>
          <input
            type="text"
            value={username}
            onChange={(e) => setUsername(e.target.value)}
            autoComplete="username"
            required
          />
        </label>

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
            autoComplete="new-password"
            required
          />
        </label>

        {error && <div className="auth-error">{error}</div>}

        <button className="auth-submit" type="submit" disabled={pending}>
          {pending ? "Setting up..." : "Create account"}
        </button>
      </form>
    </div>
  );
}
