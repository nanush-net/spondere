import { useEffect, useState, type FormEvent } from "react";
import { Button } from "../ui/Button";
import { CollapsibleSection } from "../ui/CollapsibleSection";
import { LabeledField } from "../config/LabeledField";
import {
  useChangePassword,
  useProfile,
  useUpdateProfile,
} from "../../queries/useUser";

// Self-service surface: the caller's profile and password. No admin operations
// live here. The new password travels only to the local client process, which
// derives the keys and swaps the server-side token - after a change, every
// other session is revoked and this one survives.
export function UserViewport() {
  return (
    <div className="viewport-content">
      <div className="viewport-header">
        <span className="viewport-header-title">User</span>
      </div>
      <div className="account-body">
        <ProfileSection />
        <PasswordSection />
      </div>
    </div>
  );
}

function ProfileSection() {
  const profile = useProfile();
  const updateProfile = useUpdateProfile();

  const [username, setUsername] = useState("");
  const [email, setEmail] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [saved, setSaved] = useState(false);

  // Seed the fields from the server once it answers; a refetch after a save
  // re-seeds them, which is the same value the user just saved.
  useEffect(() => {
    if (profile.data) {
      setUsername(profile.data.username);
      setEmail(profile.data.email);
    }
  }, [profile.data]);

  const dirty =
    profile.data !== undefined &&
    (username.trim() !== profile.data.username || email.trim() !== profile.data.email);

  const submit = async (event: FormEvent) => {
    event.preventDefault();
    setError(null);
    setSaved(false);

    const name = username.trim();
    const mail = email.trim();
    if (!name || !mail) {
      setError("Name and email are both required.");
      return;
    }

    const result = await updateProfile.mutateAsync({ username: name, email: mail });
    if (!result.ok) {
      setError(result.error ?? "The profile could not be saved.");
      return;
    }
    setSaved(true);
  };

  return (
    <CollapsibleSection title="Profile">
      {profile.isLoading && <p className="account-section-note">Loading…</p>}
      {profile.isError && (
        <p className="account-error">Could not load the profile. Try again.</p>
      )}
      {profile.data && (
        <form className="account-form" onSubmit={(event) => void submit(event)}>
          <LabeledField label="Name">
            <input
              className="text-input"
              value={username}
              onChange={(event) => {
                setUsername(event.target.value);
                setSaved(false);
              }}
              autoComplete="name"
            />
          </LabeledField>
          <LabeledField label="Email">
            <input
              className="text-input"
              type="email"
              value={email}
              onChange={(event) => {
                setEmail(event.target.value);
                setSaved(false);
              }}
              autoComplete="email"
            />
          </LabeledField>
          <p className="account-section-note">User id: {profile.data.userId}</p>
          <div className="account-form-actions">
            <Button type="submit" variant="solid" tone="primary" disabled={!dirty || updateProfile.isPending}>
              Save
            </Button>
            {saved && <span className="account-saved">Saved</span>}
          </div>
          {error && <p className="account-error">{error}</p>}
        </form>
      )}
    </CollapsibleSection>
  );
}

function PasswordSection() {
  const changePassword = useChangePassword();

  const [currentPassword, setCurrentPassword] = useState("");
  const [newPassword, setNewPassword] = useState("");
  const [confirmPassword, setConfirmPassword] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [done, setDone] = useState(false);

  const submit = async (event: FormEvent) => {
    event.preventDefault();
    setError(null);
    setDone(false);

    if (!currentPassword) {
      setError("Enter your current password.");
      return;
    }
    if (newPassword.length < 4) {
      setError("The new password must be at least 4 characters.");
      return;
    }
    if (newPassword !== confirmPassword) {
      setError("The new passwords do not match.");
      return;
    }

    const result = await changePassword.mutateAsync({ currentPassword, newPassword });
    if (!result.ok) {
      setError(result.error ?? "The password could not be changed.");
      return;
    }
    setCurrentPassword("");
    setNewPassword("");
    setConfirmPassword("");
    setDone(true);
  };

  return (
    <CollapsibleSection title="Password">
      <p className="account-section-note">
        Changing the password signs out every other session. This one stays signed in.
      </p>
      <form className="account-form" onSubmit={(event) => void submit(event)}>
        <LabeledField label="Current password">
          <input
            className="text-input"
            type="password"
            value={currentPassword}
            onChange={(event) => setCurrentPassword(event.target.value)}
            autoComplete="current-password"
          />
        </LabeledField>
        <LabeledField label="New password">
          <input
            className="text-input"
            type="password"
            value={newPassword}
            onChange={(event) => setNewPassword(event.target.value)}
            autoComplete="new-password"
          />
        </LabeledField>
        <LabeledField label="Confirm new password">
          <input
            className="text-input"
            type="password"
            value={confirmPassword}
            onChange={(event) => setConfirmPassword(event.target.value)}
            autoComplete="new-password"
          />
        </LabeledField>
        <div className="account-form-actions">
          <Button type="submit" variant="solid" tone="primary" disabled={changePassword.isPending}>
            Change password
          </Button>
          {done && <span className="account-saved">Password changed. Other sessions were signed out.</span>}
        </div>
        {error && <p className="account-error">{error}</p>}
      </form>
    </CollapsibleSection>
  );
}
