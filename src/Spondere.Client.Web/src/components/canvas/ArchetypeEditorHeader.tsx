import { useRef, useState } from "react";
import { PanelLeft, PanelLeftClose, PanelRight, PanelRightClose, Check, Save, Download, Upload, Copy } from "lucide-react";
import { IconButton } from "../ui/IconButton";
import { EditableName } from "../ui/EditableName";
import { useEditorStore } from "../../store/editorStore";
import { useSaveArchetype } from "../../queries/useSaveArchetype";
import { useValidateGraph } from "../../queries/useValidateGraph";
import { useExportArchetype } from "../../queries/useExportArchetype";
import { useImportArchetype } from "../../queries/useImportArchetype";
import { editorHistory } from "../../lib/editorHistory";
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
  // Read-only mode: the caller may not edit this archetype (a shared archetype
  // owned by someone else). No rename, no counts, no validate/save - a clone
  // action takes their place.
  readOnly?: boolean;
  // The name to show when no editor document exists (read-only mode).
  fallbackName?: string;
  // Clone this archetype into the caller's private catalog. readOnly only.
  onClone?: () => void;
  clonePending?: boolean;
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
  readOnly = false,
  fallbackName,
  onClone,
  clonePending = false,
}: ArchetypeEditorHeaderProps) {
  const editorDoc = useEditorStore((s) => s.editors[editorKey]);
  const saveArchetype = useSaveArchetype();
  const validateGraph = useValidateGraph(editorKey);
  const exportArchetype = useExportArchetype();
  const fileInputRef = useRef<HTMLInputElement>(null);
  // Export reads the stored archetype, so the open editor's unsaved changes
  // would be missing from the file unless the user saves first.
  const [exportPrompt, setExportPrompt] = useState(false);
  const {
    importFile,
    notice: importNotice,
    dismissNotice,
    openFromNotice,
  } = useImportArchetype(onImported);

  const name = editorDoc?.name ?? fallbackName ?? "";
  const nodeCount = editorDoc?.nodes.length ?? 0;

  const commit = (next: string) => {
    editorHistory.renameEditor(editorKey, next);
  };

  const handleExport = () => {
    if (readOnly) {
      // Nothing is open to save; export the stored graph as-is.
      exportArchetype.mutate(editorKey);
      return;
    }
    if (!editorDoc) return;
    if (editorDoc.isDirty) {
      setExportPrompt(true);
      return;
    }
    exportArchetype.mutate(editorKey);
  };

  const saveAndExport = async () => {
    try {
      await saveArchetype.mutateAsync(editorKey);
    } catch {
      // The save failed, so the store is not what the user would expect in the
      // file. Keep the prompt open so the export does not silently carry a
      // stale snapshot; the save error surfaces through the save path.
      return;
    }
    setExportPrompt(false);
    exportArchetype.mutate(editorKey);
  };

  // Import: the client process parses, validates and creates. A rejected file
  // creates nothing and the failure is reported in a notice. Shared with the
  // catalog's import action so both land the same way.
  const handleImportFile = (file: File) => {
    void importFile(file);
  };

  return (
    <div className="archetype-editor-header">
      {!readOnly && (
        <IconButton icon={paletteVisible ? PanelLeftClose : PanelLeft} tooltip="Toggle palette" framed active={paletteVisible} onClick={onTogglePalette} />
      )}

      {readOnly ? (
        <span className="archetype-editor-header__name">{name}</span>
      ) : (
        <EditableName
          value={name}
          onCommit={commit}
          className="archetype-editor-header__name"
          tooltip="Double-click to rename"
        />
      )}

      {!readOnly && (
        <>
          <span className="archetype-editor-header__count">{nodeCount} nodes</span>
          <span className="archetype-editor-header__count">0 triggers</span>
        </>
      )}

      <div className="archetype-editor-header__actions">
        <IconButton icon={Upload} tooltip="Export JSON" framed onClick={handleExport} />
        <IconButton icon={Download} tooltip="Import JSON" framed onClick={() => fileInputRef.current?.click()} />
        {readOnly ? (
          <IconButton
            icon={Copy}
            tooltip="Clone into a private archetype you can edit. To clone a working instance, copy it from the catalog instead."
            framed
            disabled={clonePending}
            onClick={onClone}
          />
        ) : (
          <>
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
          </>
        )}
        <input
          ref={fileInputRef}
          type="file"
          accept="application/json,.json"
          hidden
          onChange={(e) => {
            const file = e.target.files?.[0];
            e.target.value = "";
            if (file) handleImportFile(file);
          }}
        />
      </div>

      {!readOnly && <ValidationBadge editorKey={editorKey} />}

      {!readOnly && (
        <IconButton icon={inspectorVisible ? PanelRightClose : PanelRight} tooltip="Toggle inspector" framed active={inspectorVisible} className="archetype-editor-header__inspector-toggle" onClick={onToggleInspector} />
      )}

      <Modal
        open={exportPrompt}
        onClose={() => setExportPrompt(false)}
        title="Unsaved changes"
        message="This archetype has unsaved changes. The export carries the stored version, so those changes would be missing from the file."
        buttons={[
          { label: "Cancel", onClick: () => setExportPrompt(false) },
          {
            label: "Export stored version",
            onClick: () => {
              setExportPrompt(false);
              exportArchetype.mutate(editorKey);
            },
          },
          { label: "Save and export", tone: "primary", onClick: () => void saveAndExport() },
        ]}
      />
      <Modal
        open={importNotice !== null}
        onClose={dismissNotice}
        title={importNotice?.kind === "issues" ? "Imported with issues" : "Import failed"}
        message={importNotice?.message ?? ""}
        buttons={
          importNotice?.kind === "issues"
            ? [
                { label: "Close", onClick: dismissNotice },
                { label: "Open in editor", tone: "primary", onClick: openFromNotice },
              ]
            : [{ label: "Close", onClick: dismissNotice }]
        }
      />
    </div>
  );
}
