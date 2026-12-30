import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useHubs } from "../connection/HubContext";
import { queryKeys } from "./keys";
import type {
  AdminSessionDto,
  AdminUserDto,
  HubResult,
  IssuedPairingTokenDto,
  PairingTargetsDto,
  PairingTokenDto,
} from "../types/admin";

// Every admin read and write goes through the AdminHub. The server is the
// only enforcement point: a refused operation comes back as a HubResult the
// caller renders, anything else throws. The role check here would be cosmetic,
// so none is made - the admin gates live in the tab wiring instead.

// Every user, without credentials. Never null.
export function useAdminUsers() {
  const { admin } = useHubs();

  return useQuery<AdminUserDto[]>({
    queryKey: queryKeys.adminUsers(),
    queryFn: async () => await admin.invoke<AdminUserDto[]>("ListUsers"),
  });
}

export interface CreateUserInput {
  username: string;
  email: string;
  password: string;
  role: "admin" | "user";
}

// Creates a user. The initial password is set by the admin and conveyed
// out-of-band. The result carries the server's refusal, or the created user.
export function useCreateUser() {
  const { admin } = useHubs();
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: async (input: CreateUserInput): Promise<HubResult<AdminUserDto>> =>
      await admin.invoke<HubResult<AdminUserDto>>("CreateUser", input.username, input.email, input.password, input.role),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: queryKeys.adminUsers() });
    },
  });
}

// Removes a user: the server archives their directory, revokes their sessions,
// and deletes the record. Self-removal and last-admin removal are refused; the
// refusal message comes back in the HubResult.
export function useRemoveUser() {
  const { admin } = useHubs();
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: async (userId: string): Promise<HubResult<boolean>> =>
      await admin.invoke<HubResult<boolean>>("RemoveUser", userId),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: queryKeys.adminUsers() });
      queryClient.invalidateQueries({ queryKey: queryKeys.adminSessions() });
    },
  });
}

// Issued sessions, optionally for one user. The raw token is never recoverable;
// the id is for revocation only.
export function useAdminSessions(userId?: string) {
  const { admin } = useHubs();

  return useQuery<AdminSessionDto[]>({
    queryKey: queryKeys.adminSessions(userId),
    queryFn: async () => await admin.invoke<AdminSessionDto[]>("ListSessions", userId ?? null),
  });
}

// Revokes one session by its listed id.
export function useRevokeSession() {
  const { admin } = useHubs();
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: async (sessionId: string): Promise<HubResult<boolean>> =>
      await admin.invoke<HubResult<boolean>>("RevokeSession", sessionId),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: queryKeys.adminSessions() });
    },
  });
}

// The unexpired pairing tokens, metadata only.
export function usePairingTokens() {
  const { admin } = useHubs();

  return useQuery<PairingTokenDto[]>({
    queryKey: queryKeys.adminPairingTokens(),
    queryFn: async () => await admin.invoke<PairingTokenDto[]>("ListPairingTokens"),
  });
}

// The addresses an issued pairing token may carry, plus the one this client is
// connected to. The admin picks one when issuing.
export function usePairingAddresses() {
  const { admin } = useHubs();

  return useQuery<PairingTargetsDto>({
    queryKey: queryKeys.adminPairingAddresses(),
    queryFn: async () => await admin.invoke<PairingTargetsDto>("GetPairingAddresses"),
  });
}

// Issues a pairing token. The token itself is returned exactly once, in the
// mutation's result; it is never listed again.
export function useIssuePairingToken() {
  const { admin } = useHubs();
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: async (address: string): Promise<HubResult<IssuedPairingTokenDto>> =>
      await admin.invoke<HubResult<IssuedPairingTokenDto>>("IssuePairingToken", address),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: queryKeys.adminPairingTokens() });
    },
  });
}

// Revokes a pairing token. An unknown or expired id is a silent success.
export function useRevokePairingToken() {
  const { admin } = useHubs();
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: async (tokenId: string): Promise<void> => {
      await admin.invoke("RevokePairingToken", tokenId);
    },
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: queryKeys.adminPairingTokens() });
    },
  });
}
