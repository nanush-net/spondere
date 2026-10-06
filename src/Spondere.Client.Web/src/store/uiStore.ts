import { create } from "zustand";
import { persist, createJSONStorage } from "zustand/middleware";

// UI-only state. No SignalR path. Persisted to sessionStorage.
// Active viewport drives SubscribeProjection/UnsubscribeProjection lifecycle.
// (D-UI-049: Zustand + persist for UI-only state.)
export interface UIState {
  activeStreamId: string | null;
  activePanel: string;
  sidebarOpen: boolean;
  setActiveStream: (id: string | null) => void;
  setActivePanel: (panel: string) => void;
  toggleSidebar: () => void;
}

export const useUIStore = create<UIState>()(
  persist(
    (set) => ({
      activeStreamId: null,
      activePanel: "roster",
      sidebarOpen: true,
      setActiveStream: (id) => set({ activeStreamId: id }),
      setActivePanel: (panel) => set({ activePanel: panel }),
      toggleSidebar: () => set((s) => ({ sidebarOpen: !s.sidebarOpen })),
    }),
    {
      name: "spondere-ui",
      storage: createJSONStorage(() => sessionStorage),
    },
  ),
);