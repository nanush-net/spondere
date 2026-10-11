import { useConfigStore } from "../../store/configStore";
import { useEditorStore } from "../../store/editorStore";

// The unsaved-changes indicator (D-CS-053): a warning dot shown on a viewport
// tab while that surface has edits that differ from what is persisted. One
// visual, two thin subscribers that read their own store - the config store
// (instance/stream buffers) and the editor store (archetype documents).
//
// Each subscriber watches its store itself, so the dot updates without
// re-rendering the layout - which matters because FlexLayout destroys and
// recreates tab content on switch.

// The visual: a dot, or nothing when there is nothing unsaved.
export function UnsavedDot({ visible }: { visible: boolean }) {
  if (!visible) return null;
  return <span className="viewport-tab-unsaved" aria-label="Unsaved changes" />;
}

// Config surfaces (instance config, stream config). scopeKey is
// "instance:<id>" or "stream:<id>" (see lib/scopeKey).
export function ConfigUnsavedDot({ scopeKey }: { scopeKey: string }) {
  const unsaved = useConfigStore((s) => s.unsaved[scopeKey] ?? false);
  return <UnsavedDot visible={unsaved} />;
}

// Archetype editor. Reads the editor document's isDirty flag - the same signal
// the save/close guard reads.
export function ArchetypeUnsavedDot({ editorKey }: { editorKey: string }) {
  const dirty = useEditorStore((s) => s.editors[editorKey]?.isDirty ?? false);
  return <UnsavedDot visible={dirty} />;
}
