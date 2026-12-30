// Wire types for the admin and self-service surfaces. Mirrors the DTOs in
// Spondere.Client/Server/AdminDtos.cs. SignalR serializes camelCase; a Guid
// arrives as a string; a DateTimeOffset arrives as an ISO-8601 string.

/** The outcome of a hub call whose refusal the browser needs to act on. Mirrors HubResult<T>. */
export interface HubResult<T> {
  ok: boolean;
  error: string | null;
  value: T | null;
}

/** One user as the admin list reports them. */
export interface AdminUserDto {
  userId: string;
  username: string;
  email: string;
  role: "admin" | "user";
  createdAt: string;
}

/** One issued auth session, identified by an opaque id. The raw token is never recoverable. */
export interface AdminSessionDto {
  id: string;
  userId: string;
  createdAt: string;
}

/** One issued pairing token, metadata only. */
export interface PairingTokenDto {
  tokenId: string;
  createdAt: string;
  expiresAt: string;
}

/** A freshly issued pairing token. Returned exactly once; never listed again. */
export interface IssuedPairingTokenDto {
  token: string;
  expiresAt: string;
}

/** The addresses an issued pairing token may carry, plus the one this client is connected to. */
export interface PairingTargetsDto {
  addresses: string[];
  connected: string | null;
}

/** The caller's own identity, as the server reports it. */
export interface AuthMeDto {
  userId: string;
  username: string;
  email: string;
  role: "admin" | "user";
}
