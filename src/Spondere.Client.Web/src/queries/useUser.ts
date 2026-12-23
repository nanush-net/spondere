import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useHubs } from "../connection/HubContext";
import { queryKeys } from "./keys";
import type { AuthMeDto, HubResult } from "../types/admin";

// Self-service reads and writes go through the UserHub. Every operation acts
// on the calling user; the browser never names another user. The new password
// reaches the client process over the local connection, which derives the keys
// and swaps the server-side token - the new password never goes to the server,
// but the browser must not invent work the hub already does for it.

// The caller's own identity, as the server reports it.
export function useProfile() {
  const { user } = useHubs();

  return useQuery<AuthMeDto>({
    queryKey: queryKeys.userProfile(),
    queryFn: async () => await user.invoke<AuthMeDto>("GetProfile"),
  });
}

export interface UpdateProfileInput {
  username: string;
  email: string;
}

// Replaces the caller's display name and email. The server enforces email
// uniqueness; a refusal comes back in the HubResult for inline display.
// The user id is immutable and is not part of the input.
export function useUpdateProfile() {
  const { user } = useHubs();
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: async (input: UpdateProfileInput): Promise<HubResult<AuthMeDto>> =>
      await user.invoke<HubResult<AuthMeDto>>("UpdateProfile", input.username, input.email),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: queryKeys.userProfile() });
    },
  });
}

export interface ChangePasswordInput {
  currentPassword: string;
  newPassword: string;
}

// Changes the caller's password. On success the server has revoked every
// session and issued a fresh token, which the client has swapped in - the
// browser session is unaffected. Other sessions are signed out.
export function useChangePassword() {
  const { user } = useHubs();

  return useMutation({
    mutationFn: async (input: ChangePasswordInput): Promise<HubResult<boolean>> =>
      await user.invoke<HubResult<boolean>>("ChangePassword", input.currentPassword, input.newPassword),
  });
}
