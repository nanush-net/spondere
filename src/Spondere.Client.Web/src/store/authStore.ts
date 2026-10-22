import { create } from "zustand";
import { persist, createJSONStorage } from "zustand/middleware";

// The browser's session token, and the sign-in state that goes with it.
//
// The token is what every hub connection and HTTP request carries. It lives in
// sessionStorage so a refresh keeps the user signed in - the client process
// still holds the token in memory, so a client restart ends the session and the
// next request comes back 401. That is the intended lifetime: the session
// belongs to a running client process.
//
// Not TanStack Query: this is not server data with a cache, it is the browser's
// own credential. UI-only state is Zustand + sessionStorage.
interface AuthState {
  sessionToken: string | null;
  setSessionToken: (token: string) => void;
  clearSessionToken: () => void;
}

export const useAuthStore = create<AuthState>()(
  persist(
    (set) => ({
      sessionToken: null,
      setSessionToken: (token) => set({ sessionToken: token }),
      clearSessionToken: () => set({ sessionToken: null }),
    }),
    {
      name: "spondere-auth",
      storage: createJSONStorage(() => sessionStorage),
    },
  ),
);

// Read the token outside React. The hub builder and the fetch wrapper both need
// it at call time, not at render time.
export function currentSessionToken(): string | null {
  return useAuthStore.getState().sessionToken;
}
