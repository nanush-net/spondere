import { useRef, useState } from 'react';
import { Archive, ArrowRight, Copy, Download, Pencil, Plus, Share2, Trash2, Upload } from 'lucide-react';
import { Button } from '../ui/Button';
import { IconButton } from '../ui/IconButton';
import { Badge } from '../ui/Badge';
import { Tooltip } from '../ui/Tooltip';
import { Modal } from '../ui/Modal';
import { cx } from '../../lib/cx';
import { useHubs } from '../../connection/HubContext';
import { useArchetypes } from '../../queries/useArchetypes';
import { useCreateArchetype } from '../../queries/useCreateArchetype';
import { useSaveArchetype } from '../../queries/useSaveArchetype';
import { useDeleteArchetype } from '../../queries/useDeleteArchetype';
import { validateEditor } from '../../queries/useValidateGraph';
import { useEditorStore } from '../../store/editorStore';
import { useInstances } from '../../queries/useInstances';
import { useExportArchetype } from '../../queries/useExportArchetype';
import { useImportArchetype } from '../../queries/useImportArchetype';
import { useArchiveShared, useCopyArchetypeToPrivate, usePublishArchetype } from '../../queries/useSharing';
import { ArchiveSharedModal, ShareErrorModal } from './SharingModals';
import { SharedBadge } from '../ui/SharedBadge';
import type { Archetype, Instance } from '../../types/entities';

interface CatalogArchetypesProps {
  // Open the graph editor for an archetype. The entity always exists first -
  // "New archetype" creates it before calling this.
  onOpenArchetypeEditor: (archetypeId: string, name: string) => void;
  // Switch to the Instances viewport scoped to this archetype.
  onShowInstancesOfArchetype: (archetypeId: string) => void;
  highlightedArchetypeId: string | null;
}

// Archetypes viewport body: every archetype as a table row.
//
// An archetype carries real attributes - node count, how many instances it
// backs, and whether it has been validated - so it holds columns the same way
// the instance table does. Creating one needs no form: the name and the graph
// both belong to the editor, so the section header carries the actions instead
// of a create card.
//
// The instance count is a link, not an expander: the instances themselves are
// the Instances viewport's content, and duplicating a name-only list of them
// here would be a worse copy of that table.
export function CatalogArchetypes({
  onOpenArchetypeEditor,
  onShowInstancesOfArchetype,
  highlightedArchetypeId,
}: CatalogArchetypesProps) {
  const { data: archetypes, isLoading } = useArchetypes();
  const { data: instances } = useInstances();
  const createArchetype = useCreateArchetype();
  const fileInputRef = useRef<HTMLInputElement>(null);
  // A refused import creates nothing, so there is no entity to report on - the
  // failure is reported in a notice instead.
  const {
    importFile,
    notice: importNotice,
    dismissNotice,
    openFromNotice,
  } = useImportArchetype(onOpenArchetypeEditor);

  // Create the entity first (the client process mints the ID), then
  // open its editor with the real ID. No browser-minted IDs.
  const handleNewArchetype = async () => {
    const archetype = await createArchetype.mutateAsync('New Archetype');
    onOpenArchetypeEditor(archetype.id, archetype.name ?? 'New Archetype');
  };

  // Import lands the same way the editor header's import does: the client
  // process parses, validates and creates, then the editor opens on the result.
  const handleImportFile = (file: File) => {
    void importFile(file);
  };

  const instancesByArchetypeRef = new Map<string, Instance[]>();
  for (const instance of instances ?? []) {
    const existing = instancesByArchetypeRef.get(instance.archetypeRef);
    if (existing) existing.push(instance);
    else instancesByArchetypeRef.set(instance.archetypeRef, [instance]);
  }

  const rows = archetypes ?? [];

  return (
    <div className="archetype-surface">
      <section className="archetype-section">
        <header className="archetype-section-header">
          <span className="archetype-section-title">Archetypes</span>
          <span className="archetype-section-count">{rows.length}</span>

          <div className="archetype-section-actions">
            <Button
              size="s"
              variant="ghost"
              icon={Download}
              onClick={() => fileInputRef.current?.click()}
              disabled={createArchetype.isPending}
            >
              Import
            </Button>
            <Button
              size="s"
              variant="ghost"
              icon={Plus}
              onClick={() => void handleNewArchetype()}
              disabled={createArchetype.isPending}
            >
              New archetype
            </Button>
          </div>

          <input
            ref={fileInputRef}
            type="file"
            accept="application/json,.json"
            hidden
            onChange={(event) => {
              const file = event.target.files?.[0];
              event.target.value = '';
              if (file) handleImportFile(file);
            }}
          />
        </header>

        {isLoading && <span className="catalog-empty">Loading…</span>}

        {!isLoading && rows.length === 0 && (
          <span className="catalog-empty">No archetypes yet.</span>
        )}

        {!isLoading && rows.length > 0 && (
          <div className="archetype-table">
            <div className="archetype-table-head">
              <div className="archetype-table-head-main">
                <span>Archetype</span>
                <span>Nodes</span>
                <span>Status</span>
              </div>
              <span>Instances</span>
              <span />
            </div>

            <div className="archetype-list">
              {rows.map((archetype) => (
                <CatalogArchetypeRow
                  key={archetype.id}
                  archetype={archetype}
                  instances={instancesByArchetypeRef.get(archetype.id) ?? []}
                  onOpenArchetypeEditor={onOpenArchetypeEditor}
                  onShowInstancesOfArchetype={onShowInstancesOfArchetype}
                  highlighted={highlightedArchetypeId === archetype.id}
                />
              ))}
            </div>
          </div>
        )}
      </section>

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

interface CatalogArchetypeRowProps {
  archetype: Archetype;
  instances: Instance[];
  onOpenArchetypeEditor: (archetypeId: string, name: string) => void;
  onShowInstancesOfArchetype: (archetypeId: string) => void;
  highlighted: boolean;
}

// One archetype. The row itself opens the editor - that is the thing you do
// with an archetype - and its tooltip says so, because a bare row gives no sign
// it is clickable. The controls in the row do their own job instead.
function CatalogArchetypeRow({
  archetype,
  instances,
  onOpenArchetypeEditor,
  onShowInstancesOfArchetype,
  highlighted,
}: CatalogArchetypeRowProps) {
  const displayName = archetype.name ?? archetype.id.slice(0, 8);
  const nodeCount = archetype.graph?.nodes.length ?? 0;
  const instanceCount = instances.length;
  const isShared = archetype.isShared === true;
  const canEdit = archetype.canEdit ?? true;
  const canArchiveShared = archetype.canArchive === true;
  // The stored validation hash is the one honest signal of state the entity
  // carries: empty means it has never passed validation, or was edited since.
  const validated = archetype.validationHash.length > 0;

  const deleteArchetype = useDeleteArchetype();
  const createArchetype = useCreateArchetype();
  const saveArchetype = useSaveArchetype();
  const exportArchetype = useExportArchetype();
  const publishArchetype = usePublishArchetype();
  const copyToPrivate = useCopyArchetypeToPrivate();
  const archiveShared = useArchiveShared();
  const { editor } = useHubs();
  // The confirmation is open, and the outcome of a refused delete. A refusal is
  // not a dialog failure: the archetype is still there and the user has to act
  // on the instances first, so it reports in place of the confirmation body.
  const [confirming, setConfirming] = useState(false);
  const [refusal, setRefusal] = useState<string[] | null>(null);
  const [confirmArchive, setConfirmArchive] = useState(false);
  const [archiveError, setArchiveError] = useState<string | null>(null);
  const [shareError, setShareError] = useState<string | null>(null);

  const openEditor = () => onOpenArchetypeEditor(archetype.id, displayName);

  // Duplicate is a file-free import: create the entity, seed a fresh editor
  // from this archetype, then validate and save the copy - the copy's badge
  // reflects its own validation, not the source's.
  const handleDuplicate = async () => {
    const name = `${displayName} copy`;
    const created = await createArchetype.mutateAsync(name);

    useEditorStore.getState().openEditor(
      created.id,
      name,
      archetype.graph,
      archetype.layout,
      null,
      archetype.projections ?? null,
      archetype.controlTriggerBindings ?? null,
      archetype.entryNodeId ?? null,
      true,
      archetype.notes ?? null,
    );

    void validateEditor(editor, created.id).then((passed) => {
      if (passed) saveArchetype.mutate(created.id);
    });

    onOpenArchetypeEditor(created.id, name);
  };
  const openInstances = () => onShowInstancesOfArchetype(archetype.id);

  const closeConfirm = () => {
    setConfirming(false);
    setRefusal(null);
  };

  const handleConfirmDelete = async () => {
    const result = await deleteArchetype.mutateAsync(archetype.id);
    if (result.status === "Referenced") {
      setRefusal(result.referencingInstanceIds);
      return;
    }
    closeConfirm();
  };

  // Export the stored archetype, straight from the client process.
  const handleExport = () => {
    exportArchetype.mutate(archetype.id);
  };

  // Publishing is the server's decision: a refusal comes back as the server's
  // message, shown verbatim in a modal.
  const handlePublish = async () => {
    const result = await publishArchetype.mutateAsync(archetype.id);
    if (!result.ok) setShareError(result.error ?? 'The archetype could not be published.');
  };

  // Copies this archetype into the caller's private store. The refusal message
  // renders in the shared error modal.
  const handleCopyToPrivate = async () => {
    const result = await copyToPrivate.mutateAsync(archetype.id);
    if (!result.ok) setShareError(result.error ?? 'The archetype could not be copied.');
  };

  const closeArchiveConfirm = () => {
    setConfirmArchive(false);
    setArchiveError(null);
  };

  const handleConfirmArchive = async () => {
    const result = await archiveShared.mutateAsync({ kind: 'Archetype', id: archetype.id });
    if (!result.ok) {
      setArchiveError(result.error ?? 'The archetype could not be archived.');
      return;
    }
    closeArchiveConfirm();
  };

  // Controls own their own gesture; the row opens the editor.
  const stopRowClick = (event: { stopPropagation: () => void }) => event.stopPropagation();

  return (
    <div
      className={cx('archetype-row', highlighted && 'archetype-row--highlighted')}
      onClick={openEditor}
      role="button"
      tabIndex={0}
      aria-label={`Open ${displayName} in the archetype editor`}
      onKeyDown={(event) => {
        if (event.key === 'Enter' || event.key === ' ') {
          event.preventDefault();
          openEditor();
        }
      }}
    >
      {/* The tooltip rides the row's main region rather than the whole row: the
          controls to its right do something else, and a tooltip promising the
          editor over a control that does not open it would be a lie. */}
      <Tooltip content="Open Archetype Editor" side="top">
        <div className="archetype-row-main">
          <span className="archetype-row-name">{displayName}</span>
          <span className="archetype-row-count">{nodeCount}</span>
          <div className="archetype-row-cell">
            {isShared && <SharedBadge ownerName={archetype.ownerName} />}
            {validated ? (
              <Badge tone="primary" shape="tag" tooltip="The graph passed validation and has not changed since.">
                Validated
              </Badge>
            ) : (
              <Badge tone="neutral" shape="tag" tooltip="The graph has not passed validation, or was edited since it last did.">
                Unvalidated
              </Badge>
            )}
          </div>
        </div>
      </Tooltip>

      <div className="archetype-row-cell" onClick={stopRowClick}>
        {instanceCount > 0 ? (
          <Tooltip content={`Show ${instanceCount} ${instanceCount === 1 ? 'instance' : 'instances'}`} side="top">
            <button className="archetype-row-instances" onClick={openInstances}>
              {instanceCount}
              <ArrowRight size={10} />
            </button>
          </Tooltip>
        ) : (
          <span className="archetype-row-count archetype-row-count--zero">0</span>
        )}
      </div>

      <div className="archetype-row-actions" onClick={stopRowClick}>
        <IconButton icon={Plus} tooltip="New instance" size={22} iconSize={13} onClick={openInstances} />
        {canEdit && (
          <IconButton icon={Pencil} tooltip="Edit graph" size={22} iconSize={13} onClick={openEditor} />
        )}
        {isShared ? (
          <IconButton
            icon={Copy}
            tooltip="Copy to private"
            size={22}
            iconSize={13}
            disabled={copyToPrivate.isPending}
            onClick={() => void handleCopyToPrivate()}
          />
        ) : (
          <>
            <IconButton
              icon={Share2}
              tooltip="Publish to shared catalog"
              size={22}
              iconSize={13}
              disabled={publishArchetype.isPending}
              onClick={() => void handlePublish()}
            />
            <IconButton
              icon={Copy}
              tooltip="Duplicate archetype"
              size={22}
              iconSize={13}
              disabled={createArchetype.isPending}
              onClick={() => void handleDuplicate()}
            />
          </>
        )}
        <IconButton icon={Upload} tooltip="Export JSON" size={22} iconSize={13} onClick={handleExport} />
        {isShared ? (
          canArchiveShared && (
            <IconButton
              icon={Archive}
              tooltip="Archive shared archetype"
              size={22}
              iconSize={13}
              onClick={() => setConfirmArchive(true)}
            />
          )
        ) : (
          <IconButton
            icon={Trash2}
            tooltip="Delete archetype"
            size={22}
            iconSize={13}
            onClick={() => setConfirming(true)}
          />
        )}
      </div>

      <Modal
        open={confirming}
        onClose={closeConfirm}
        title={refusal === null ? "Delete archetype" : "Cannot delete archetype"}
        buttons={
          refusal === null
            ? [
                { label: "Cancel", onClick: closeConfirm },
                {
                  label: deleteArchetype.isPending ? "Deleting…" : "Delete",
                  tone: "danger",
                  onClick: () => void handleConfirmDelete(),
                },
              ]
            : [{ label: "Close", onClick: closeConfirm }]
        }
      >
        {refusal === null ? (
          <p className="modal-message">
            Delete &ldquo;{displayName}&rdquo;? Its graph, projections, and control bindings are removed. This
            cannot be undone.
          </p>
        ) : (
          <div className="archetype-delete-refusal">
            <p className="modal-message">
              &ldquo;{displayName}&rdquo; is still used by{" "}
              {refusal.length === 1 ? "an instance" : `${refusal.length} instances`}. Remove or repoint{" "}
              {refusal.length === 1 ? "it" : "them"} first, then delete the archetype.
            </p>
            <ul className="archetype-delete-refusal-list">
              {refusal.map((instanceId) => (
                <li key={instanceId}>{instances.find((instance) => instance.id === instanceId)?.name ?? instanceId}</li>
              ))}
            </ul>
          </div>
        )}
      </Modal>

      <ArchiveSharedModal
        open={confirmArchive}
        kind="archetype"
        name={displayName}
        isPending={archiveShared.isPending}
        error={archiveError}
        onCancel={closeArchiveConfirm}
        onConfirm={() => void handleConfirmArchive()}
      />

      <ShareErrorModal error={shareError} onClose={() => setShareError(null)} />
    </div>
  );
}
