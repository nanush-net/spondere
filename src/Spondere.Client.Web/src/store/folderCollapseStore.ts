import { create } from "zustand";
import { persist, createJSONStorage } from "zustand/middleware";

// Which folder groups are collapsed, per instance. UI-only state: it originates
// in the browser and has no server source. Zustand + sessionStorage, per the
// web UI invariants, keyed `${instanceId}:${folderName}` so two instances'
// same-named folders collapse independently. Unfiled streams carry no header
// and no state.
//
// A folder with no streams renders collapsed until the user expands it; the
// store holds only explicit choices, and the component supplies the empty
// default.
interface FolderCollapseState {
  collapsed: Record<string, boolean>;
  // Sets the stored collapse state. The component passes the effective current
  // value (stored or the empty-group default) so toggling always inverts what
  // the user sees.
  setCollapsed: (key: string, collapsed: boolean) => void;
  // Drops stored keys for an instance that name folders no longer present, so
  // sessionStorage does not accumulate state for deleted or renamed folders.
  // Keys belonging to other instances are untouched.
  pruneStale: (instanceId: string, validKeys: string[]) => void;
}

export function folderGroupKey(instanceId: string, folder: string): string {
  return `${instanceId}:${folder}`;
}

export const useFolderCollapse = create<FolderCollapseState>()(
  persist(
    (set) => ({
      collapsed: {},
      setCollapsed: (key, collapsed) =>
        set((state) => ({ collapsed: { ...state.collapsed, [key]: collapsed } })),
      pruneStale: (instanceId, validKeys) =>
        set((state) => {
          const prefix = `${instanceId}:`;
          const valid = new Set(validKeys);
          const next = Object.fromEntries(
            Object.entries(state.collapsed).filter(
              ([key]) => !key.startsWith(prefix) || valid.has(key),
            ),
          );
          return Object.keys(next).length === Object.keys(state.collapsed).length
            ? state
            : { collapsed: next };
        }),
    }),
    {
      name: "spondere-folder-collapse",
      storage: createJSONStorage(() => sessionStorage),
    },
  ),
);
