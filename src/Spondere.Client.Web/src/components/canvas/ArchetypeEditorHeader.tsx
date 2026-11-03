import { useRef, useState } from "react";
import { PanelLeft, PanelLeftClose, PanelRight, PanelRightClose, Check, Save, Download, Upload } from "lucide-react";
import { IconButton } from "../ui/IconButton";
import { EditableName } from "../ui/EditableName";
import { useHubs } from "../../connection/HubContext";
import { useEditorStore } from "../../store/editorStore";
import { useSaveArchetype } from "../../queries/useSaveArchetype";
import { useValidateGraph } from "../../queries/useValidateGraph";
import { useCreateArchetype } from "../../queries/useCreateArchetype";
import { editorHistory } from "../../lib/editorHistory";
import { exportArchetypeDocument } from "../../lib/exportImport";
import { importArchetypeFile } from "../../lib/importArchetype";
import { ValidationBadge } from "./ValidationBadge";
import { Modal } from "../ui/Modal";

interface ArchetypeEditorHeaderProps {
  editorKey: string;
  paletteVisible: boolean;
  inspectorVisible: boolean;
  onTogglePalette: () => void;
  onToggleInspector: () => void;
  // Open the editor for a newly imported archetype (its server-minted id).
  onImported: (archetypeId: string, name: string) => void;
}

// Archetype editor header: the editable name, live node count, trigger count,
// the palette and inspector toggles, and the validate/save/export/import
// actions. Save routes to the update path; Validate runs full validation (a
// spinner shows the call, no modal - it returns in milliseconds). The dirty dot
// shows on the editor tab (ArchetypeUnsavedDot), not here.
export function ArchetypeEditorHeader({
  editorKey,
  paletteVisible,
  inspectorVisible,
  onTogglePalette,
  onToggleInspector,
  onImported,
}: ArchetypeEditorHeaderProps) {
  const editorDoc = useEditorStore((s) => s.editors[editorKey]);
  const saveArchetype = useSaveArchetype();
  const validateGraph = useValidateGraph(editorKey);
  const createArchetype = useCreateArchetype();
  const { editor } = useHubs();
  const fileInputRef = useRef<HTMLInputElement>(null);
  // A refused import creates nothing and opens no editor, so the failure is
  // reported in a notice rather than against an entity.
  const [importFailed, setImportFailed] = useState(false);

  const name = editorDoc?.name ?? "";
  const nodeCount = editorDoc?.nodes.length ?? 0;

  const commit = (next: string) => {
    editorHistory.renameEditor(editorKey, next);
  };

  const handleExport = () => {
    if (!editorDoc) return;
    exportArchetypeDocument(editorKey, editorDoc);
  };

  // Import: parse the file, create a new archetype (server-minted id), seed its
  // editor with the imported graph, then validate to surface issues. A parse
  // failure (corrupted JSON) opens nothing. Shared with the catalog's import
  // action so both land the same way.
  const handleImportFile = async (file: File) => {
    const imported = await importArchetypeFile(
      file,
      editor,
      (name) => createArchetype.mutateAsync(name),
      (archetypeId) => saveArchetype.mutate(archetypeId),
    );

    if (!imported) {
      setImportFailed(true);
      return;
    }

    onImported(imported.archetypeId, imported.name);
  };

  return (
    <div className="archetype-editor-header">
      <IconButton icon={paletteVisible ? PanelLeftClose : PanelLeft} tooltip="Toggle palette" framed active={paletteVisible} onClick={onTogglePalette} />

      <EditableName
        value={name}
        onCommit={commit}
        className="archetype-editor-header__name"
        tooltip="Double-click to rename"
      />

      <span className="archetype-editor-header__count">{nodeCount} nodes</span>
      <span className="archetype-editor-header__count">0 triggers</span>

      <div className="archetype-editor-header__actions">
        <IconButton icon={Upload} tooltip="Export JSON" framed onClick={handleExport} />
        <IconButton icon={Download} tooltip="Import JSON" framed onClick={() => fileInputRef.current?.click()} />
        <IconButton
          icon={Check}
          tooltip={validateGraph.isPending ? "Validating…" : "Validate"}
          framed
          disabled={validateGraph.isPending}
          onClick={() => validateGraph.mutate()}
        />
        <IconButton
          icon={Save}
          tooltip="Save"
          framed
          disabled={saveArchetype.isPending}
          onClick={() => saveArchetype.mutate(editorKey)}
        />
        <input
          ref={fileInputRef}
          type="file"
          accept="application/json,.json"
          hidden
          onChange={(e) => {
            const file = e.target.files?.[0];
            e.target.value = "";
            if (file) void handleImportFile(file);
          }}
        />
      </div>

      <ValidationBadge editorKey={editorKey} />

      <IconButton icon={inspectorVisible ? PanelRightClose : PanelRight} tooltip="Toggle inspector" framed active={inspectorVisible} className="archetype-editor-header__inspector-toggle" onClick={onToggleInspector} />

      <Modal
        open={importFailed}
        onClose={() => setImportFailed(false)}
        title="Import failed"
        message="Could not import: the file is not a valid archetype."
        buttons={[{ label: "Close", onClick: () => setImportFailed(false) }]}
      />
    </div>
  );
}
