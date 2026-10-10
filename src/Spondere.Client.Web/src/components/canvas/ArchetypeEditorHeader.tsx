import { useState } from "react";
import { PanelLeft, PanelLeftClose, PanelRight, PanelRightClose, Check, Save } from "lucide-react";
import { IconButton } from "../ui/IconButton";
import { useEditorStore } from "../../store/editorStore";

interface ArchetypeEditorHeaderProps {
  editorKey: string;
  paletteVisible: boolean;
  inspectorVisible: boolean;
  onTogglePalette: () => void;
  onToggleInspector: () => void;
}

// Archetype editor header: the editable name, live node count, trigger count,
// the palette and inspector toggles, and the (disabled) validate/save actions.
// The name edits the edit store directly - there is no save path in step 9, so
// no hub call. Validate and save land in step 11; both render disabled (their
// tooltip only appears once enabled).
export function ArchetypeEditorHeader({
  editorKey,
  paletteVisible,
  inspectorVisible,
  onTogglePalette,
  onToggleInspector,
}: ArchetypeEditorHeaderProps) {
  const editorDoc = useEditorStore((s) => s.editors[editorKey]);
  const renameEditor = useEditorStore((s) => s.renameEditor);
  const [editing, setEditing] = useState(false);
  const [draft, setDraft] = useState("");

  const name = editorDoc?.name ?? "";
  const nodeCount = editorDoc?.nodes.length ?? 0;

  const beginEdit = () => {
    setDraft(name);
    setEditing(true);
  };

  const commit = () => {
    setEditing(false);
    const trimmed = draft.trim();
    if (trimmed.length === 0 || trimmed === name) return;
    renameEditor(editorKey, trimmed);
  };

  return (
    <div className="archetype-editor-header">
      <IconButton icon={paletteVisible ? PanelLeftClose : PanelLeft} tooltip="Toggle palette" framed active={paletteVisible} onClick={onTogglePalette} />

      {editing ? (
        <input
          className="archetype-editor-header__name-input"
          value={draft}
          autoFocus
          onChange={(e) => setDraft(e.target.value)}
          onBlur={commit}
          onKeyDown={(e) => {
            if (e.key === "Enter") commit();
            else if (e.key === "Escape") setEditing(false);
          }}
        />
      ) : (
        <span
          className="archetype-editor-header__name"
          onDoubleClick={beginEdit}
          title="Double-click to rename"
        >
          {name}
        </span>
      )}

      <span className="archetype-editor-header__count">{nodeCount} nodes</span>
      <span className="archetype-editor-header__count">0 triggers</span>

      <div className="archetype-editor-header__actions">
        <IconButton icon={Check} tooltip="Validate" framed disabled />
        <IconButton icon={Save} tooltip="Save" framed disabled />
      </div>

      <IconButton icon={inspectorVisible ? PanelRightClose : PanelRight} tooltip="Toggle inspector" framed active={inspectorVisible} className="archetype-editor-header__inspector-toggle" onClick={onToggleInspector} />
    </div>
  );
}
