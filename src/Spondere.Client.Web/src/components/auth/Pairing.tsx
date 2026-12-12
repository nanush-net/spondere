import { useState, type FormEvent } from "react";
import { AuthBrand } from "./AuthBrand";

// The pairing screen. A client that has never trusted a remote server cannot
// sign in: every request would fail the certificate check before reaching a
// route. The user pastes the token the admin handed over out of band, and this
// screen turns it into a pinned certificate.
//
// Nothing is stored here. The token is sent once and forgotten; the pin it
// produces lives in the client process.
export function Pairing({ onPaired }: { onPaired: () => void }) {
  const [token, setToken] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [pending, setPending] = useState(false);

  async function submit(event: FormEvent) {
    event.preventDefault();
    setPending(true);
    setError(null);

    try {
      const response = await fetch("/auth/pair", {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ pairingToken: token }),
      });

      if (!response.ok) {
        setError("The client process did not answer. Check that it is running.");
        return;
      }

      const body = (await response.json()) as { serverUrl?: string; error?: string };

      if (body.error) {
        setError(body.error);
        return;
      }

      onPaired();
    } finally {
      setPending(false);
    }
  }

  return (
    <div className="auth-gate">
      <AuthBrand />
      <form className="auth-card" onSubmit={submit}>
        <div>
          <div className="auth-card-title">Pair this client</div>
          <div className="auth-card-subtitle">
            Paste the pairing token from your server's administrator. It expires, and it
            works once.
          </div>
        </div>

        <label className="auth-field">
          <span className="auth-field-label">Pairing token</span>
          <input
            type="text"
            value={token}
            onChange={(e) => setToken(e.target.value)}
            placeholder="spondere://pair?addr=..."
            autoComplete="off"
            spellCheck={false}
            required
          />
        </label>

        {error && <div className="auth-error">{error}</div>}

        <button className="auth-submit" type="submit" disabled={pending}>
          {pending ? "Pairing..." : "Pair"}
        </button>
      </form>
    </div>
  );
}
