import { create } from "zustand";
import { persist, createJSONStorage } from "zustand/middleware";

// The project the last stream was created in, so the new-stream modal opens on
// the project the user is actually working in rather than on the first one.
//
// UI-only state: it originates in the browser and has no server source. Zustand
// + sessionStorage, per the web UI invariants - a second state system for it
// would be a defect.
interface LastUsedProjectState {
  projectId: string | null;
  remember: (projectId: string) => void;
}

export const useLastUsedProject = create<LastUsedProjectState>()(
  persist(
    (set) => ({
      projectId: null,
      remember: (projectId) => set({ projectId }),
    }),
    {
      name: "spondere-last-used-project",
      storage: createJSONStorage(() => sessionStorage),
    },
  ),
);
