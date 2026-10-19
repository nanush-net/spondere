import { create } from 'zustand';

// Cross-pane navigation state for the catalog viewports.
//
// Two things live here, both because each catalog entity is its own viewport:
// a blink highlight for a row the eye has to find, and the archetype filters the
// Instances surface is scoped to. The source pane and the destination pane are
// separate tabs, so neither can be parent state. UI-only, session-scoped, not
// persisted.
const HIGHLIGHT_MS = 2000;

interface CatalogNavState {
  highlightedArchetypeId: string | null;
  highlightedInstanceId: string | null;
  // When non-empty, the Instances viewport shows only these archetypes'
  // instances, and each one rides in the search bar as a removable tag.
  instanceFilterArchetypeIds: string[];

  highlightArchetype: (archetypeId: string) => void;
  highlightInstance: (instanceId: string) => void;
  // Replace the whole set - the path an archetype row uses when it sends you to
  // its instances.
  setInstanceFilters: (archetypeIds: string[]) => void;
  // Add one, ignoring a repeat. The path a badge picked from the search
  // autocomplete uses.
  addInstanceFilter: (archetypeId: string) => void;
  removeInstanceFilter: (archetypeId: string) => void;
}

// Timers live outside the store: they are not state the UI reads, and replacing
// a pending clear must not re-render anything.
let archetypeTimer: number | null = null;
let instanceTimer: number | null = null;

export const useCatalogNavStore = create<CatalogNavState>()((set, get) => ({
  highlightedArchetypeId: null,
  highlightedInstanceId: null,
  instanceFilterArchetypeIds: [],

  highlightArchetype: (archetypeId) => {
    set({ highlightedArchetypeId: archetypeId });
    if (archetypeTimer !== null) window.clearTimeout(archetypeTimer);
    archetypeTimer = window.setTimeout(() => {
      archetypeTimer = null;
      set({ highlightedArchetypeId: null });
    }, HIGHLIGHT_MS);
  },

  highlightInstance: (instanceId) => {
    set({ highlightedInstanceId: instanceId });
    if (instanceTimer !== null) window.clearTimeout(instanceTimer);
    instanceTimer = window.setTimeout(() => {
      instanceTimer = null;
      set({ highlightedInstanceId: null });
    }, HIGHLIGHT_MS);
  },

  setInstanceFilters: (archetypeIds) => set({ instanceFilterArchetypeIds: archetypeIds }),

  addInstanceFilter: (archetypeId) => {
    const current = get().instanceFilterArchetypeIds;
    if (current.includes(archetypeId)) return;
    set({ instanceFilterArchetypeIds: [...current, archetypeId] });
  },

  removeInstanceFilter: (archetypeId) =>
    set({
      instanceFilterArchetypeIds: get().instanceFilterArchetypeIds.filter(
        (candidate) => candidate !== archetypeId,
      ),
    }),
}));
