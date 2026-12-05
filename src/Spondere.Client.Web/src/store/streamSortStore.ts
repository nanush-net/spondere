import { create } from "zustand";
import { persist, createJSONStorage } from "zustand/middleware";

// How the stream lists are ordered: by name, or by the time of the stream's last
// event. One preference for every pane that lists streams - the roster and the
// projects pane are the same streams seen from two sides, and they must not
// disagree about their order.
//
// UI-only state: it originates in the browser and has no server source. Zustand +
// sessionStorage, per the web UI invariants.
export type StreamSortBy = "date" | "name";
export type SortDirection = "asc" | "desc";

interface StreamSortState {
  by: StreamSortBy;
  direction: SortDirection;
  // Choosing the active mode flips its direction; choosing the other mode
  // switches to it and keeps the direction the list already runs in.
  choose: (by: StreamSortBy) => void;
}

// Date, newest first: a stream list reads as a session list, so the stream that
// ran most recently belongs at the top.
export const useStreamSort = create<StreamSortState>()(
  persist(
    (set) => ({
      by: "date",
      direction: "desc",
      choose: (by) =>
        set((state) =>
          state.by === by
            ? { direction: state.direction === "asc" ? "desc" : "asc" }
            : { by, direction: state.direction },
        ),
    }),
    {
      name: "spondere-stream-sort",
      storage: createJSONStorage(() => sessionStorage),
    },
  ),
);
