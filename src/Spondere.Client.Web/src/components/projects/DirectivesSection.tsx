import { useState } from 'react';
import { useQueryClient } from '@tanstack/react-query';
import { Pencil, X } from 'lucide-react';
import { Badge } from '../ui/Badge';
import { IconButton } from '../ui/IconButton';
import { EditableName } from '../ui/EditableName';
import { CollapsibleCard } from '../ui/CollapsibleCard';
import { Modal } from '../ui/Modal';
import { AddCard } from './AddCard';
import { InlineAddForm } from './InlineAddForm';
import { MarkdownField } from './MarkdownField';
import { CollapsibleSection } from '../ui/CollapsibleSection';
import { useHubs } from '../../connection/HubContext';
import { queryKeys } from '../../queries/keys';
import type { Directive, Project } from '../../types/entities';

interface DirectivesSectionProps {
  project: Project;
}

// The project's standing instructions: one named directive each, applied to all
// work in the project.
//
// Directives are project context, not skills. A skill is a reusable prompt
// fragment picked per instance; a directive belongs to the project and applies
// wherever its streams run.
export function DirectivesSection({ project }: DirectivesSectionProps) {
  const { entity } = useHubs();
  const queryClient = useQueryClient();
  const [adding, setAdding] = useState(false);

  // The write returns the updated project, so the one cache entry it belongs to is
  // refreshed here rather than by a push.
  const save = async (directives: Directive[]) => {
    await entity.invoke('UpdateProjectDirectives', project.id, directives);
    await queryClient.invalidateQueries({ queryKey: queryKeys.project(project.id) });
  };

  // A directive is renamed by rewriting the list, because the directive list is the
  // one field the project's write path replaces whole. Its text is carried across
  // untouched, so a rename never disturbs what the directive says.
  const rename = (index: number, name: string) => {
    void save(
      project.directives.map((directive, current) =>
        current === index ? { ...directive, name } : directive,
      ),
    );
  };

  const setText = (index: number, text: string) => {
    void save(
      project.directives.map((directive, current) =>
        current === index ? { ...directive, text } : directive,
      ),
    );
  };

  const remove = (index: number) => {
    void save(project.directives.filter((_, current) => current !== index));
  };

  return (
    <CollapsibleSection title="Directives" count={project.directives.length} defaultOpen={false}>
      {adding ? (
        <InlineAddForm
          title="New directive"
          label="Directive name"
          placeholder="House style"
          submitLabel="Add"
          onSubmit={async (name) => {
            await save([...project.directives, { name, text: '' }]);
          }}
          onClose={() => setAdding(false)}
        />
      ) : (
        <AddCard label="Add directive" onClick={() => setAdding(true)} />
      )}

      {project.directives.length === 0 && !adding && (
        <p className="project-section-empty">
          No directives. A directive applies to all work in the project.
        </p>
      )}

      {project.directives.map((directive, index) => (
        <DirectiveCard
          key={`${directive.name}-${index}`}
          directive={directive}
          onRename={(name) => rename(index, name)}
          onTextCommit={(text) => setText(index, text)}
          onRemove={() => remove(index)}
        />
      ))}
    </CollapsibleSection>
  );
}

interface DirectiveCardProps {
  directive: Directive;
  onRename: (name: string) => void;
  onTextCommit: (text: string) => void;
  onRemove: () => void;
}

// One directive: its name on the card's band, its text in the body. The same card
// the inspector and the pool list put around a named thing, so a directive reads
// as one item among its siblings rather than as a heading followed by loose prose.
//
// The name is renamed from the band, and the pencil is what says so: a directive's
// band is also its fold, so a double-click there would have to mean both "open"
// and "rename" and would be good at neither. The pencil enters the same in-place
// edit a double-click enters elsewhere, so the gesture and its result are the ones
// the rest of the app uses.
//
// A directive with no text opens on first render, because it is the one being
// written; one that has text folds away, because its band already names it. A
// directive that has no text says so on its band, so folding it does not hide
// that it applies nothing.
function DirectiveCard({ directive, onRename, onTextCommit, onRemove }: DirectiveCardProps) {
  const [renameToken, setRenameToken] = useState(0);
  const [confirmingRemove, setConfirmingRemove] = useState(false);
  const empty = directive.text.trim().length === 0;

  return (
    <>
      <CollapsibleCard
        title={
          // The name owns its own gestures. Both a click and a key have to stop
          // here: the fold trigger listens for Enter and Space to open and close,
          // so without this a space typed into a rename field would be swallowed
          // and an Enter that commits the name would also fold the card out from
          // under it.
          <span
            onClick={(event) => event.stopPropagation()}
            onKeyDown={(event) => event.stopPropagation()}
          >
            <EditableName
              value={directive.name}
              onCommit={onRename}
              tooltip="Rename directive"
              editRequestToken={renameToken}
            />
          </span>
        }
        defaultOpen={empty}
        headerTrailing={
          <>
            {empty && (
              <Badge tooltip="This directive has no text yet, so it applies nothing.">
                no text
              </Badge>
            )}
            <IconButton
              icon={Pencil}
              tooltip="Rename directive"
              size={20}
              iconSize={12}
              onClick={() => setRenameToken((token) => token + 1)}
            />
            <IconButton
              icon={X}
              tooltip="Remove directive"
              size={20}
              iconSize={12}
              onClick={() => setConfirmingRemove(true)}
            />
          </>
        }
      >
        <MarkdownField value={directive.text} onCommit={onTextCommit} emptyLabel="No text." />
      </CollapsibleCard>

      {/* Removing a directive discards whatever it says, and its text is written
          in a field with no undo of its own, so the confirmation is what stands
          between a misclick and a lost paragraph. */}
      <Modal
        open={confirmingRemove}
        onClose={() => setConfirmingRemove(false)}
        title="Remove directive"
        message={`Are you sure you want to delete the Directive "${directive.name}"? The Directive will be deleted.`}
        buttons={[
          { label: 'Cancel', onClick: () => setConfirmingRemove(false) },
          {
            label: 'Remove',
            tone: 'danger',
            onClick: () => {
              setConfirmingRemove(false);
              onRemove();
            },
          },
        ]}
      />
    </>
  );
}
