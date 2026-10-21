import { useState } from "react";

import { Button } from "../ui/Button";
import { useClearEndpointSecret, useSetEndpointSecret } from "../../queries/usePoolMutations";
import { useEndpointSecretPresence } from "../../queries/usePools";

interface EndpointSecretFieldProps {
  poolId: string;
  endpointEntryId: string;
}

// An endpoint's credential. The credential is not an entry property: it lives
// outside the pool, keyed by the entry id, and the host never returns its value.
// So this field writes through its own path and renders presence rather than
// content - which is also why it sits outside the declared-field list rather
// than being a PoolEntryField the type would have to declare.
//
// The pool id goes with every call because the host writes the credential to the
// store of that pool's scope. A server-scope endpoint dispatches on the server,
// so its key belongs there; a local-scope endpoint dispatches here.
//
// The endpoint must be saved before a credential can be attached: the key is the
// entry id, so an unsaved entry has nothing to attach to.
export function EndpointSecretField({ poolId, endpointEntryId }: EndpointSecretFieldProps) {
  const { data: hasSecret, isLoading } = useEndpointSecretPresence(poolId, endpointEntryId);
  const setSecret = useSetEndpointSecret();
  const clearSecret = useClearEndpointSecret();

  const [draft, setDraft] = useState("");

  const canSave = draft.trim().length > 0;

  const handleSave = () => {
    if (!canSave) return;

    // The draft clears only when the write lands. A failed write keeps what was
    // typed on screen, and the field says so - a credential that silently failed
    // to save is indistinguishable from one that was never entered.
    setSecret.mutate(
      { poolId, endpointEntryId, apiKey: draft.trim() },
      { onSuccess: () => setDraft("") },
    );
  };

  const handleClear = () => {
    clearSecret.mutate({ poolId, endpointEntryId });
  };

  const failing = setSecret.isError || clearSecret.isError;

  const status = isLoading
    ? "Checking…"
    : hasSecret
      ? "A credential is stored for this endpoint."
      : "No credential. The endpoint dispatches unauthenticated.";

  return (
    <div className="pool-field pool-field--wide">
      <div className="pool-field-label-row">
        <span className="pool-field-label">Credential</span>
      </div>

      <p className="pool-field-hint">{status}</p>

      <div className="pool-secret-row">
        <input
          className={`pool-input${failing ? " pool-input--invalid" : ""}`}
          type="password"
          value={draft}
          placeholder={failing ? "Could not save the credential" : hasSecret ? "Replace credential" : "API key"}
          autoComplete="off"
          aria-invalid={failing}
          onChange={(event) => setDraft(event.target.value)}
        />

        <Button size="s" variant="solid" tone="primary" onClick={handleSave} disabled={!canSave}>
          Save
        </Button>
        {hasSecret && (
          <Button size="s" variant="ghost" tone="danger" onClick={handleClear}>
            Clear
          </Button>
        )}
      </div>
    </div>
  );
}
