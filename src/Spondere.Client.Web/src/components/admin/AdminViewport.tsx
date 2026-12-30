import { useEffect, useState, type FormEvent } from "react";
import { Button } from "../ui/Button";
import { CollapsibleSection } from "../ui/CollapsibleSection";
import { LabeledField } from "../config/LabeledField";
import { Modal } from "../ui/Modal";
import { copyText } from "../../lib/clipboard";
import {
  useAdminSessions,
  useAdminUsers,
  useCreateUser,
  useIssuePairingToken,
  usePairingAddresses,
  usePairingTokens,
  useRemoveUser,
  useRevokePairingToken,
  useRevokeSession,
} from "../../queries/useAdmin";
import { useProfile } from "../../queries/useUser";
import type { AdminUserDto, IssuedPairingTokenDto } from "../../types/admin";

// The admin surface: users, pairing tokens, and sessions, stacked on one
// scrollable page. Everything here is also enforced server-side; this view
// only renders and relays.
export function AdminViewport() {
  return (
    <div className="viewport-content">
      <div className="viewport-header">
        <span className="viewport-header-title">Admin Panel</span>
      </div>
      <div className="account-body">
        <UsersSection />
        <PairingSection />
        <SessionsSection />
      </div>
    </div>
  );
}

function UsersSection() {
  const users = useAdminUsers();
  const profile = useProfile();
  const createUser = useCreateUser();
  const removeUser = useRemoveUser();

  const [username, setUsername] = useState("");
  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  const [role, setRole] = useState<"admin" | "user">("user");
  const [createError, setCreateError] = useState<string | null>(null);

  const [pendingRemoval, setPendingRemoval] = useState<AdminUserDto | null>(null);
  const [removalError, setRemovalError] = useState<string | null>(null);

  const submit = async (event: FormEvent) => {
    event.preventDefault();
    setCreateError(null);

    if (!username.trim() || !email.trim()) {
      setCreateError("Name and email are both required.");
      return;
    }
    if (password.length < 4) {
      setCreateError("The initial password must be at least 4 characters.");
      return;
    }

    const result = await createUser.mutateAsync({
      username: username.trim(),
      email: email.trim(),
      password,
      role,
    });
    if (!result.ok) {
      setCreateError(result.error ?? "The user could not be created.");
      return;
    }
    setUsername("");
    setEmail("");
    setPassword("");
    setRole("user");
  };

  const confirmRemoval = async () => {
    if (!pendingRemoval) return;
    setRemovalError(null);
    const result = await removeUser.mutateAsync(pendingRemoval.userId);
    if (!result.ok) {
      setRemovalError(result.error ?? "The user could not be removed.");
      return;
    }
    setPendingRemoval(null);
  };

  const currentUserId = profile.data?.userId;

  return (
    <CollapsibleSection title="Users" count={users.data?.length}>

      <form className="account-create-row" onSubmit={(event) => void submit(event)}>
        <LabeledField label="Name">
          <input className="text-input" value={username} onChange={(e) => setUsername(e.target.value)} autoComplete="off" />
        </LabeledField>
        <LabeledField label="Email">
          <input className="text-input" type="email" value={email} onChange={(e) => setEmail(e.target.value)} autoComplete="off" />
        </LabeledField>
        <LabeledField label="Password">
          <input className="text-input" type="password" value={password} onChange={(e) => setPassword(e.target.value)} autoComplete="new-password" />
        </LabeledField>
        <LabeledField label="Role">
          <select className="select-input" value={role} onChange={(e) => setRole(e.target.value as "admin" | "user")}>
            <option value="user">user</option>
            <option value="admin">admin</option>
          </select>
        </LabeledField>
        <Button type="submit" variant="solid" tone="primary" disabled={createUser.isPending}>
          Add user
        </Button>
      </form>
      {createError && <p className="account-error">{createError}</p>}

      {users.isLoading && <p className="account-section-note">Loading users…</p>}
      {users.isError && <p className="account-error">Could not load the users.</p>}
      {users.data && (
        <div className="account-list">
          {users.data.map((user) => (
            <div key={user.userId} className="account-row">
              <div className="account-row-main">
                <span className="account-row-primary">
                  {user.username}
                  {user.userId === currentUserId && <span className="account-section-note"> (you)</span>}
                </span>
                <span className="account-row-secondary">
                  {user.email} · {user.role} · created {new Date(user.createdAt).toLocaleString()}
                </span>
              </div>
              <div className="account-row-actions">
                <Button
                  variant="ghost"
                  tone="danger"
                  size="s"
                  onClick={() => {
                    setRemovalError(null);
                    setPendingRemoval(user);
                  }}
                >
                  Remove
                </Button>
              </div>
            </div>
          ))}
        </div>
      )}

      <Modal
        open={pendingRemoval !== null}
        onClose={() => setPendingRemoval(null)}
        title="Remove user"
        buttons={[
          { label: "Cancel", tone: "default", onClick: () => setPendingRemoval(null) },
          {
            label: "Remove",
            tone: "danger",
            onClick: () => void confirmRemoval(),
            disabled: removeUser.isPending,
          },
        ]}
      >
        <p className="modal-message">
          Remove {pendingRemoval?.username}? Their data is archived, their sessions are revoked,
          and the account is deleted. This cannot be undone from here.
        </p>
        {removalError && <p className="account-error">{removalError}</p>}
      </Modal>
    </CollapsibleSection>
  );
}

function PairingSection() {
  const tokens = usePairingTokens();
  const addresses = usePairingAddresses();
  const issueToken = useIssuePairingToken();
  const revokeToken = useRevokePairingToken();

  const [selectedAddress, setSelectedAddress] = useState<string | null>(null);
  const [issued, setIssued] = useState<IssuedPairingTokenDto | null>(null);
  const [copied, setCopied] = useState(false);
  const [issueError, setIssueError] = useState<string | null>(null);
  const [now, setNow] = useState(() => Date.now());

  // The admin picks the address the token carries. The default is the address
  // this client is connected to, falling back to the first configured one.
  const options = addresses.data?.addresses ?? [];
  const connected = addresses.data?.connected ?? null;
  const connectedMatch = connected
    ? options.find((option) => option.toLowerCase() === connected.toLowerCase())
    : undefined;
  const selected = selectedAddress ?? connectedMatch ?? options[0] ?? null;

  // The countdown ticks only while an issued token is on screen.
  useEffect(() => {
    if (!issued) return;
    const id = setInterval(() => setNow(Date.now()), 1000);
    return () => clearInterval(id);
  }, [issued]);

  const remainingMs = issued ? new Date(issued.expiresAt).getTime() - now : 0;

  const issue = async () => {
    if (!selected) return;
    setIssueError(null);
    setCopied(false);
    const result = await issueToken.mutateAsync(selected);
    if (!result.ok || !result.value) {
      setIssueError(result.error ?? "The pairing token could not be issued.");
      return;
    }
    setIssued(result.value);
  };

  const copy = async () => {
    if (!issued) return;
    if (await copyText(issued.token)) {
      setCopied(true);
      window.setTimeout(() => setCopied(false), 2000);
    }
  };

  const formatRemaining = (ms: number): string => {
    if (ms <= 0) return "expired";
    const totalSeconds = Math.floor(ms / 1000);
    const minutes = Math.floor(totalSeconds / 60);
    const seconds = totalSeconds % 60;
    return `${minutes}:${seconds.toString().padStart(2, "0")}`;
  };

  return (
    <CollapsibleSection title="Pairing tokens" count={tokens.data?.length}>
      <p className="account-section-note">
        A pairing token lets a new device complete sign-in. The token is shown once, at issue time.
      </p>

      {issued && (
        <div className="account-token-box">
          <code className="account-token-value">{issued.token}</code>
          <span className="account-token-meta">expires in {formatRemaining(remainingMs)}</span>
          <Button variant="ghost" size="s" onClick={() => void copy()}>
            {copied ? "Copied" : "Copy"}
          </Button>
          <Button variant="ghost" size="s" onClick={() => setIssued(null)}>
            Dismiss
          </Button>
        </div>
      )}
      {issueError && <p className="account-error">{issueError}</p>}

      {addresses.isError && <p className="account-error">Could not load the server addresses.</p>}
      <div className="account-form-actions">
        <select
          className="select-input"
          aria-label="Address the pairing token carries"
          value={selected ?? ""}
          onChange={(e) => setSelectedAddress(e.target.value)}
          disabled={options.length === 0}
        >
          {options.length === 0 && <option value="">No addresses configured</option>}
          {options.map((address) => (
            <option key={address} value={address}>
              {address}
            </option>
          ))}
        </select>
        <Button variant="solid" tone="primary" onClick={() => void issue()} disabled={issueToken.isPending || !selected}>
          Issue pairing token
        </Button>
      </div>

      {tokens.isLoading && <p className="account-section-note">Loading tokens…</p>}
      {tokens.isError && <p className="account-error">Could not load the pairing tokens.</p>}
      {tokens.data && tokens.data.length === 0 && (
        <p className="project-section-empty">No pairing tokens outstanding.</p>
      )}
      {tokens.data && tokens.data.length > 0 && (
        <div className="account-list">
          {tokens.data.map((token) => (
            <div key={token.tokenId} className="account-row">
              <div className="account-row-main">
                <span className="account-row-primary">
                  Issued {new Date(token.createdAt).toLocaleString()}
                </span>
                <span className="account-row-secondary">
                  expires {new Date(token.expiresAt).toLocaleString()}
                </span>
              </div>
              <div className="account-row-actions">
                <Button variant="ghost" tone="danger" size="s" onClick={() => revokeToken.mutate(token.tokenId)}>
                  Revoke
                </Button>
              </div>
            </div>
          ))}
        </div>
      )}
    </CollapsibleSection>
  );
}

function SessionsSection() {
  const users = useAdminUsers();
  const [userFilter, setUserFilter] = useState<string>("");
  const sessions = useAdminSessions(userFilter || undefined);
  const revokeSession = useRevokeSession();
  const [sessionError, setSessionError] = useState<string | null>(null);

  const namesById = new Map(users.data?.map((user) => [user.userId, user.username]) ?? []);

  const revoke = async (sessionId: string) => {
    setSessionError(null);
    const result = await revokeSession.mutateAsync(sessionId);
    if (!result.ok) {
      setSessionError(result.error ?? "The session could not be revoked.");
    }
  };

  return (
    <CollapsibleSection title="Sessions" count={sessions.data?.length}>
      <LabeledField label="Filter by user">
        <select
          className="select-input"
          value={userFilter}
          onChange={(event) => setUserFilter(event.target.value)}
        >
          <option value="">All users</option>
          {users.data?.map((user) => (
            <option key={user.userId} value={user.userId}>
              {user.username}
            </option>
          ))}
        </select>
      </LabeledField>

      {sessions.isLoading && <p className="account-section-note">Loading sessions…</p>}
      {sessions.isError && <p className="account-error">Could not load the sessions.</p>}
      {sessions.data && sessions.data.length === 0 && (
        <p className="project-section-empty">No sessions.</p>
      )}
      {sessions.data && sessions.data.length > 0 && (
        <div className="account-list">
          {sessions.data.map((session) => (
            <div key={session.id} className="account-row">
              <div className="account-row-main">
                <span className="account-row-primary">
                  {namesById.get(session.userId) ?? session.userId}
                </span>
                <span className="account-row-secondary">
                  signed in {new Date(session.createdAt).toLocaleString()} · id {session.id}
                </span>
              </div>
              <div className="account-row-actions">
                <Button
                  variant="ghost"
                  tone="danger"
                  size="s"
                  onClick={() => void revoke(session.id)}
                  disabled={revokeSession.isPending}
                >
                  Revoke
                </Button>
              </div>
            </div>
          ))}
        </div>
      )}
      {sessionError && <p className="account-error">{sessionError}</p>}
    </CollapsibleSection>
  );
}
