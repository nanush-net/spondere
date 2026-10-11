import { create } from "zustand";

// Undo/redo stack, one per editor. An UndoUnit holds the inverse and redo
// closures for one committed gesture - undo runs the inverse, redo re-applies.
// The stack knows nothing about the document model: the closures call the
// editorStore mutations. Session-scoped - not persisted, lost on close
// (D-UI-026). (D-UI-049: UI-only state is Zustand; no sessionStorage - undo
// must not survive a refresh.)
interface HistoryState {
  undoStacks: Record<string, UndoUnit[]>;
  redoStacks: Record<string, UndoUnit[]>;

  // Record a committed gesture. Pushing truncates the redo tail.
  pushUnit: (editorKey: string, unit: UndoUnit) => void;

  undo: (editorKey: string) => void;
  redo: (editorKey: string) => void;

  clear: (editorKey: string) => void;
}

export interface UndoUnit {
  undo: () => void;
  redo: () => void;
}

export const useHistoryStore = create<HistoryState>()((set, get) => ({
  undoStacks: {},
  redoStacks: {},

  pushUnit: (editorKey, unit) =>
    set((s) => ({
      undoStacks: { ...s.undoStacks, [editorKey]: [...(s.undoStacks[editorKey] ?? []), unit] },
      redoStacks: { ...s.redoStacks, [editorKey]: [] },
    })),

  undo: (editorKey) => {
    const stack = get().undoStacks[editorKey] ?? [];
    const unit = stack[stack.length - 1];
    if (!unit) return;

    set((s) => ({
      undoStacks: { ...s.undoStacks, [editorKey]: stack.slice(0, -1) },
      redoStacks: { ...s.redoStacks, [editorKey]: [...(s.redoStacks[editorKey] ?? []), unit] },
    }));
    unit.undo();
  },

  redo: (editorKey) => {
    const stack = get().redoStacks[editorKey] ?? [];
    const unit = stack[stack.length - 1];
    if (!unit) return;

    set((s) => ({
      redoStacks: { ...s.redoStacks, [editorKey]: stack.slice(0, -1) },
      undoStacks: { ...s.undoStacks, [editorKey]: [...(s.undoStacks[editorKey] ?? []), unit] },
    }));
    unit.redo();
  },

  clear: (editorKey) =>
    set((s) => {
      if (!s.undoStacks[editorKey] && !s.redoStacks[editorKey]) return s;
      const undoStacks = { ...s.undoStacks };
      const redoStacks = { ...s.redoStacks };
      delete undoStacks[editorKey];
      delete redoStacks[editorKey];
      return { undoStacks, redoStacks };
    }),
}));

// Whether the editor has anything to undo / redo (for menu state, alpha has no
// toolbar). Selector helpers keep the stack shape private to this module.
export function canUndo(editorKey: string): boolean {
  return (useHistoryStore.getState().undoStacks[editorKey]?.length ?? 0) > 0;
}

export function canRedo(editorKey: string): boolean {
  return (useHistoryStore.getState().redoStacks[editorKey]?.length ?? 0) > 0;
}
