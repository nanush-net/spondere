import { useConfigStore } from "../../store/configStore";

// The unsaved-changes indicator: a warning dot shown on a viewport tab (or pane
// tab) while the config edit buffer for that scope differs from the stored
// profile (D-CS-053). It subscribes to the store itself, so it updates without
// re-rendering the layout - which matters because FlexLayout destroys and
// recreates tab content on switch. scopeKey is "instance:<id>" or "stream:<id>".
export function UnsavedDot({ scopeKey }: { scopeKey: string }) {
  const unsaved = useConfigStore((s) => s.unsaved[scopeKey] ?? false);
  if (!unsaved) return null;
  return <span className="viewport-tab-unsaved" aria-label="Unsaved changes" />;
}
