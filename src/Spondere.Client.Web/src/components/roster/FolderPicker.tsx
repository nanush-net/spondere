import { useEffect, useMemo, useRef, useState, type KeyboardEvent } from "react";
import { cx } from "../../lib/cx";

interface FolderPickerProps {
  // The owning instance's folder registry, in creation order.
  folders: string[];
  // Commits a folder choice. null clears the folder (the "None" row).
  onCommit: (folder: string | null) => void;
  // Closes the picker without committing.
  onClose: () => void;
  // A failure from the caller's commit to show inside the panel (e.g. the
  // folder vanished in another browser). Omit when there is none.
  error?: string | null;
}

// The "move to folder" picker. A filter input over the registry, with a
// standing "None" entry at the top (clears the folder) and a "Create '<name>'"
// row when the query matches nothing. Escape closes without committing; Enter
// commits the highlighted row. Absolutely positioned inside the caller's
// relatively-positioned wrapper, directly under the triggering control.
//
// One component serves both call sites: the per-row overflow menu and the
// selection bar's bulk move.
export function FolderPicker({ folders, onCommit, onClose, error }: FolderPickerProps) {
  const [query, setQuery] = useState("");
  const [highlight, setHighlight] = useState(0);
  const rootRef = useRef<HTMLDivElement>(null);
  const inputRef = useRef<HTMLInputElement>(null);

  const trimmed = query.trim();
  const lowered = trimmed.toLowerCase();

  const filtered = useMemo(
    () =>
      lowered.length === 0
        ? folders
        : folders.filter((folder) => folder.toLowerCase().includes(lowered)),
    [folders, lowered],
  );

  const exactMatch = folders.find((folder) => folder.toLowerCase() === lowered);
  const canCreate =
    trimmed.length > 0 && trimmed.length <= 64 && exactMatch === undefined;

  // Rows in render order: the standing "None" row, the filtered registry, then
  // the create row when the query admits it. The highlight index walks this list.
  type Row = { kind: "none" } | { kind: "folder"; folder: string } | { kind: "create" };
  const rows: Row[] = [
    { kind: "none" },
    ...filtered.map((folder): Row => ({ kind: "folder", folder })),
    ...(canCreate ? [{ kind: "create" } as Row] : []),
  ];

  const clampedHighlight = Math.min(highlight, rows.length - 1);

  useEffect(() => {
    inputRef.current?.focus();
  }, []);

  useEffect(() => {
    const onPointerDown = (event: MouseEvent) => {
      if (rootRef.current?.contains(event.target as Node)) return;
      onClose();
    };
    document.addEventListener("mousedown", onPointerDown);
    return () => document.removeEventListener("mousedown", onPointerDown);
  }, [onClose]);

  const commit = (row: Row) => {
    if (row.kind === "none") onCommit(null);
    else if (row.kind === "folder") onCommit(row.folder);
    else onCommit(trimmed);
  };

  const onKeyDown = (event: KeyboardEvent<HTMLInputElement>) => {
    switch (event.key) {
      case "ArrowDown":
        event.preventDefault();
        setHighlight((value) => Math.min(value + 1, rows.length - 1));
        break;
      case "ArrowUp":
        event.preventDefault();
        setHighlight((value) => Math.max(value - 1, 0));
        break;
      case "Enter":
        event.preventDefault();
        commit(rows[clampedHighlight]);
        break;
      case "Escape":
        event.preventDefault();
        event.stopPropagation();
        onClose();
        break;
    }
  };

  return (
    <div ref={rootRef} className="folder-picker" role="listbox" aria-label="Choose a folder">
      <input
        ref={inputRef}
        className="folder-picker-input"
        type="text"
        value={query}
        placeholder="Filter folders…"
        aria-label="Filter folders"
        aria-activedescendant={`folder-picker-row-${clampedHighlight}`}
        onChange={(event) => {
          setQuery(event.target.value);
          setHighlight(0);
        }}
        onKeyDown={onKeyDown}
      />
      <div className="folder-picker-rows">
        {rows.map((row, index) => {
          const active = index === clampedHighlight;
          const key = row.kind === "folder" ? row.folder : row.kind;
          return (
            <button
              key={key}
              id={`folder-picker-row-${index}`}
              type="button"
              role="option"
              aria-selected={active}
              className={cx("folder-picker-row", active && "folder-picker-row--active")}
              onMouseEnter={() => setHighlight(index)}
              onClick={() => commit(row)}
            >
              {row.kind === "none" && <span className="folder-picker-row-none">None</span>}
              {row.kind === "folder" && <span>{row.folder}</span>}
              {row.kind === "create" && (
                <span>
                  Create <span className="folder-picker-create-name">‘{trimmed}’</span>
                </span>
              )}
            </button>
          );
        })}
        {filtered.length === 0 && !canCreate && (
          <div className="folder-picker-empty">
            {trimmed.length > 64 ? "Folder names are limited to 64 characters" : "No matching folders"}
          </div>
        )}
      </div>
      {error && <div className="folder-picker-error">{error}</div>}
    </div>
  );
}
