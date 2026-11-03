import { useState } from 'react';
import { useHubs } from '../../connection/HubContext';
import { useQueryClient } from '@tanstack/react-query';
import { FolderSearch, Pencil, X } from 'lucide-react';
import { CollapsibleCard } from '../ui/CollapsibleCard';
import { EditableName } from '../ui/EditableName';
import { IconButton } from '../ui/IconButton';
import { Modal } from '../ui/Modal';
import { AddCard } from './AddCard';
import { FileSystemPickerModal } from './FileSystemPickerModal';
import { InlineAddForm } from './InlineAddForm';
import { useFolderPicker } from './useFolderPicker';
import { queryKeys } from '../../queries/keys';
import type { KnowledgeBaseBinding, KnowledgeBaseSlot, Project } from '../../types/entities';
import type { KnowledgeBaseBindResult } from '../../types/projects';

interface KnowledgeBasesSectionProps {
  project: Project;
}

// A binding's scope, as the row's select offers it. Server-side knowledge bases do
// not serve anything in alpha, so that option is present and refused rather than
// absent: the row states what the scope will be, and the note under it says why it
// cannot be chosen yet.
type BindingScope = 'Local' | 'Server';

// Whether a location is part of the slot's content or taken out of it. The names
// arrive verbatim from the C# KnowledgeBaseBindingMode enum.
type BindingMode = 'Include' | 'Exclude';

const SCOPE_LABEL: Record<BindingScope, string> = {
  Local: 'This machine',
  Server: 'Server',
};

const MODE_LABEL: Record<BindingMode, string> = {
  Include: 'Include',
  Exclude: 'Exclude',
};

const SERVER_UNAVAILABLE_NOTE = 'Server-side knowledge bases are not available yet.';

// The project's knowledge base slots: each a named set of locations its content
// lives at.
//
// Spondere stores locations, never content. A binding names a location the slot
// reads, or one it leaves out, and the slot reads it read-only through its own tool.
// The binding is the slot's own record: it creates no filesystem access rule, so
// this surface never touches File Access.
export function KnowledgeBasesSection({ project }: KnowledgeBasesSectionProps) {
  const { projects: projectsHub } = useHubs();
  const queryClient = useQueryClient();
  const picker = useFolderPicker();
  const [adding, setAdding] = useState(false);
  const [removingSlot, setRemovingSlot] = useState<string | null>(null);
  const [refusal, setRefusal] = useState<string | null>(null);

  // A binding changes only the project entity. File Access is a separate surface, so
  // nothing here invalidates its rules.
  const refresh = async () => {
    await queryClient.invalidateQueries({ queryKey: queryKeys.project(project.id) });
  };

  // Every slot and binding mutation ends the same way: the refusal is shown, or the
  // one cache entry the write belongs to is refreshed.
  const settle = async (result: KnowledgeBaseBindResult) => {
    setRefusal(result.succeeded ? null : result.message);
    await refresh();
  };

  // A refusal from the add form is thrown rather than stored: the form shows the
  // reason under its own field and stays open with the draft, because a name the
  // service refused is fixed where it was typed.
  const addSlot = async (slotName: string) => {
    const result = await projectsHub.invoke<KnowledgeBaseBindResult>('AddKnowledgeBaseSlot', project.id, slotName);

    if (!result.succeeded) throw new Error(result.message ?? 'The slot was refused.');

    await refresh();
  };

  const renameSlot = async (slotName: string, newName: string) =>
    settle(await projectsHub.invoke<KnowledgeBaseBindResult>('RenameKnowledgeBaseSlot', project.id, slotName, newName));

  const removeSlot = async (slotName: string) => {
    setRemovingSlot(null);
    await settle(await projectsHub.invoke<KnowledgeBaseBindResult>('RemoveKnowledgeBaseSlot', project.id, slotName));
  };

  const addBinding = async (slotName: string, path: string, mode: BindingMode, includeSubfolders: boolean) =>
    settle(
      await projectsHub.invoke<KnowledgeBaseBindResult>(
        'AddKnowledgeBaseBinding',
        project.id,
        slotName,
        'Local',
        path,
        mode,
        includeSubfolders,
      ),
    );

  const removeBinding = async (slotName: string, scope: BindingScope, path: string) =>
    settle(
      await projectsHub.invoke<KnowledgeBaseBindResult>(
        'RemoveKnowledgeBaseBinding',
        project.id,
        slotName,
        scope,
        path,
      ),
    );

  // One write covers every change a row can make to a binding: a new location, its
  // mode, and the coverage of the location it has. A change that keeps the location
  // passes the current one, which the service reads as "same place, new settings".
  const replaceBinding = async (
    slotName: string,
    scope: BindingScope,
    path: string,
    newPath: string,
    mode: BindingMode,
    includeSubfolders: boolean,
  ) =>
    settle(
      await projectsHub.invoke<KnowledgeBaseBindResult>(
        'ReplaceKnowledgeBaseBinding',
        project.id,
        slotName,
        scope,
        path,
        newPath,
        mode,
        includeSubfolders,
      ),
    );

  // The same question File Access asks when a rule is added: the machine's own
  // dialog first, the in-browser picker when that dialog cannot open. Both origins
  // - binding a new location and moving an existing one - ask the same question, so
  // both go through the one picker hook, and both carry the subfolder answer the
  // picker reports.
  const addLocation = async (slotName: string) => {
    const choice = await picker.pick({ title: 'Bind a knowledge base location' });

    if (choice === null) return;

    await addBinding(slotName, choice.path, 'Include', choice.includeSubfolders);
  };

  const moveLocation = async (binding: KnowledgeBaseBinding, slotName: string) => {
    const choice = await picker.pick({ title: 'Change the knowledge base location' });

    if (choice === null) return;

    await replaceBinding(
      slotName,
      binding.scope,
      binding.path,
      choice.path,
      binding.mode,
      choice.includeSubfolders,
    );
  };

  return (
    <div className="project-knowledge-base">
      {adding ? (
        <InlineAddForm
          title="Add knowledge base"
          label="Knowledge base name"
          placeholder="codebase"
          submitLabel="Add"
          onSubmit={addSlot}
          onClose={() => setAdding(false)}
        />
      ) : (
        <AddCard label="Add knowledge base" onClick={() => setAdding(true)} />
      )}

      {project.knowledgeBaseSlots.length === 0 && !adding && (
        <p className="project-section-empty">
          No knowledge bases. A knowledge base names a role; its bindings point it at locations.
        </p>
      )}

      {refusal && <div className="project-knowledge-base-refusal">{refusal}</div>}

      {project.knowledgeBaseSlots.map((slot) => (
        <KnowledgeBaseCard
          key={slot.name}
          slot={slot}
          onRename={(newName) => void renameSlot(slot.name, newName)}
          onRemove={() => setRemovingSlot(slot.name)}
          onAddLocation={() => void addLocation(slot.name)}
          onMoveLocation={(binding) => void moveLocation(binding, slot.name)}
          onChange={(binding, mode, includeSubfolders) =>
            void replaceBinding(
              slot.name,
              binding.scope,
              binding.path,
              binding.path,
              mode,
              includeSubfolders,
            )
          }
          onRemoveBinding={(binding) => void removeBinding(slot.name, binding.scope, binding.path)}
        />
      ))}

      <Modal
        open={removingSlot !== null}
        onClose={() => setRemovingSlot(null)}
        title="Remove knowledge base"
        message={`Remove the knowledge base "${removingSlot ?? ''}"? Its bindings are removed with it.`}
        buttons={[
          { label: 'Cancel', onClick: () => setRemovingSlot(null) },
          {
            label: 'Remove',
            tone: 'danger',
            onClick: () => {
              if (removingSlot !== null) void removeSlot(removingSlot);
            },
          },
        ]}
      />

      {/* The in-browser picker, used only when this machine cannot present its own
          dialog. It sits outside the cards so a folded card does not unmount the
          surface that is answering. */}
      <FileSystemPickerModal
        open={picker.fallbackOpen}
        onClose={picker.closeFallback}
        title="Bind a knowledge base location"
        initialIncludeSubfolders={picker.fallbackIncludeSubfolders}
        initialPath={picker.fallbackStartPath}
        onSelect={picker.resolveFallback}
      />
    </div>
  );
}

interface KnowledgeBaseCardProps {
  slot: KnowledgeBaseSlot;
  onRename: (newName: string) => void;
  onRemove: () => void;
  onAddLocation: () => void;
  onMoveLocation: (binding: KnowledgeBaseBinding) => void;
  onChange: (binding: KnowledgeBaseBinding, mode: BindingMode, includeSubfolders: boolean) => void;
  onRemoveBinding: (binding: KnowledgeBaseBinding) => void;
}

// One knowledge base: its name on the card's band, its bindings in the body.
//
// The card follows the directive card: the band names the slot and carries the two
// actions that act on the whole slot, and the body holds the items that belong to
// it. An unbound slot opens on first render, because it is the one being pointed at
// a location; a slot with bindings folds away, because its band already names it.
function KnowledgeBaseCard({
  slot,
  onRename,
  onRemove,
  onAddLocation,
  onMoveLocation,
  onChange,
  onRemoveBinding,
}: KnowledgeBaseCardProps) {
  const [renameToken, setRenameToken] = useState(0);
  const unbound = slot.bindings.length === 0;

  return (
    <CollapsibleCard
      title={
        // The name owns its own gestures. Both a click and a key have to stop here:
        // the fold trigger listens for Enter and Space, so without this a space
        // typed into a rename field would be swallowed and an Enter that commits the
        // name would also fold the card out from under it.
        <span onClick={(event) => event.stopPropagation()} onKeyDown={(event) => event.stopPropagation()}>
          <EditableName value={slot.name} onCommit={onRename} tooltip="Rename knowledge base" editRequestToken={renameToken} />
        </span>
      }
      defaultOpen={unbound}
      headerTrailing={
        <>
          <IconButton
            icon={Pencil}
            tooltip="Rename knowledge base"
            size={20}
            iconSize={12}
            onClick={() => setRenameToken((token) => token + 1)}
          />
          <IconButton icon={X} tooltip="Remove knowledge base" size={20} iconSize={12} onClick={onRemove} />
        </>
      }
    >
      {unbound && <p className="project-section-empty">No locations set yet.</p>}

      {slot.bindings.map((binding) => (
        <BindingRow
          key={`${binding.scope}:${binding.path}`}
          binding={binding}
          onMove={() => onMoveLocation(binding)}
          onChange={(mode, includeSubfolders) => onChange(binding, mode, includeSubfolders)}
          onRemove={() => onRemoveBinding(binding)}
        />
      ))}

      <AddCard label="Add location" onClick={onAddLocation} />

      {/* Server-side knowledge bases are deferred, so the scope select offers the
          option and refuses it rather than hiding what the model already carries. */}
      <p className="project-knowledge-base-note">{SERVER_UNAVAILABLE_NOTE}</p>
    </CollapsibleCard>
  );
}

interface BindingRowProps {
  binding: KnowledgeBaseBinding;
  onMove: () => void;
  onChange: (mode: BindingMode, includeSubfolders: boolean) => void;
  onRemove: () => void;
}

// One bound location: where it is, the component it resolves on, whether it is
// included or excluded, and the actions that move it or remove it.
//
// The row follows a File Access rule's row, because a binding and a rule answer the
// same question about a path - what it is and what it covers - and the two read as
// one kind of thing when their rows are shaped the same. The select carries the
// scope where the rule's select carries access.
//
// The path is not edited in place the way a rule's is: a location is half of a
// binding's identity, so changing it replaces the binding rather than rewriting a
// field, and browsing is the way that replacement is asked for.
function BindingRow({ binding, onMove, onChange, onRemove }: BindingRowProps) {
  return (
    <div className="project-rule">
      <label className="project-rule-path">
        <span className="project-rule-label">Path</span>
        <input className="project-rule-path-input" value={binding.path} readOnly spellCheck={false} />
      </label>

      <label className="project-rule-field">
        <span className="project-rule-label">Scope</span>
        {/* The server option is shown and refused: the model carries the scope, and a
            hidden option would leave the row claiming every binding is local. */}
        <select className="project-rule-select" value={binding.scope} onChange={() => undefined}>
          {(Object.keys(SCOPE_LABEL) as BindingScope[]).map((option) => (
            <option key={option} value={option} disabled={option === 'Server'}>
              {SCOPE_LABEL[option]}
            </option>
          ))}
        </select>
      </label>

      <label className="project-rule-field">
        <span className="project-rule-label">Mode</span>
        <select
          className="project-rule-select"
          value={binding.mode}
          onChange={(event) => onChange(event.target.value as BindingMode, binding.includeSubfolders)}
        >
          {(Object.keys(MODE_LABEL) as BindingMode[]).map((option) => (
            <option key={option} value={option}>
              {MODE_LABEL[option]}
            </option>
          ))}
        </select>
      </label>

      <label className="project-rule-check">
        <input
          type="checkbox"
          checked={binding.includeSubfolders}
          onChange={(event) => onChange(binding.mode, event.target.checked)}
        />
        <span className="project-rule-check-label">Include subfolders</span>
      </label>

      <div className="project-rule-actions">
        <IconButton
          icon={FolderSearch}
          tooltip="Change location"
          size={26}
          iconSize={16}
          onClick={onMove}
        />
        <IconButton icon={X} tooltip="Remove location" size={26} iconSize={16} onClick={onRemove} />
      </div>
    </div>
  );
}
