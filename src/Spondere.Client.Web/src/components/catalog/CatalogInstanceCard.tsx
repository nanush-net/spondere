import {
  ChevronRight,
  ChevronDown,
  Plus,
  Settings,
  BookmarkPlus,
  BookmarkMinus,
  Trash2,
  WorkflowIcon,
  Share2,
  Copy,
  Archive,
} from 'lucide-react';
import { IconButton } from '../ui/IconButton';
import { Button } from '../ui/Button';
import { Badge } from '../ui/Badge';
import { EditableName } from '../ui/EditableName';
import { useEffect, useRef, useState, type MouseEvent } from 'react';
import { StreamRow } from '../roster/StreamRow';
import { useEnsurePromoted } from '../roster/useEnsurePromoted';
import { useHubs } from '../../connection/HubContext';
import { useInstanceProfileIssues } from '../../queries/useInstanceProfileIssues';
import { useArchetypes } from '../../queries/useArchetypes';
import { useArchiveShared, useCopyInstanceToPrivate, usePublishInstance, usePublishArchetype } from '../../queries/useSharing';
import { PromotedBadge } from '../ui/PromotedBadge';
import { ConfigIssueBadge } from '../ui/ConfigIssueBadge';
import { Modal } from '../ui/Modal';
import { NewStreamModal } from '../roster/NewStreamModal';
import { GroupedStreamList } from '../roster/GroupedStreamList';
import { CopyToPrivateModal } from './CopyToPrivateModal';
import { ArchiveSharedModal, ShareErrorModal } from './SharingModals';
import { SharedBadge } from '../ui/SharedBadge';
import type { Promoted, EventStream, Instance } from '../../types/entities';

interface CatalogInstanceCardProps {
  instance: Instance;
  promoted: Promoted | null;
  streams: EventStream[];
  onOpenStream: (stream: EventStream) => void;
  onOpenConfig: (instanceId: string, archetypeId: string, title: string) => void;
  archetypeName?: string;
  onOpenArchetype?: () => void;
  highlighted?: boolean;
  // Which of the row's actions are offered. Promote and archive act on the whole
  // installation, so a surface showing one project's slice omits them; the
  // navigational actions stay.
  actions?: { promote: boolean; archive: boolean };
  // Locks the new-stream action to one project, for a surface already scoped to
  // it. Omit to let the modal ask.
  newStreamProjectId?: string;
}

// One instance in the catalog table: a grid row aligned to the column header,
// then - expanded - its streams as a named section recessed beneath it.
//
// The header is the whole click target for expand/collapse. Every interactive
// child stops propagation, so the name can still be double-clicked to rename,
// the icons still act, and a single click on the name does nothing on its own -
// renaming is the name's gesture, and the caret or the header toggles.
export function CatalogInstanceCard({
  instance,
  promoted,
  streams,
  onOpenStream,
  onOpenConfig,
  archetypeName,
  onOpenArchetype,
  highlighted = false,
  actions = { promote: true, archive: true },
  newStreamProjectId,
}: CatalogInstanceCardProps) {
  const { entity } = useHubs();
  const ensurePromoted = useEnsurePromoted(promoted, instance, entity);
  const { data: profileIssues } = useInstanceProfileIssues(instance.id);
  const [expanded, setExpanded] = useState(false);
  const [confirmDelete, setConfirmDelete] = useState(false);
  const [namingStream, setNamingStream] = useState(false);
  const cardRef = useRef<HTMLDivElement>(null);

  const displayName = instance.name ?? 'Unnamed instance';
  const isShared = instance.isShared === true;
  const canEdit = instance.canEdit ?? true;
  const canArchiveShared = instance.canArchive === true;

  const publishInstance = usePublishInstance();
  const publishArchetype = usePublishArchetype();
  const copyInstanceToPrivate = useCopyInstanceToPrivate();
  const archiveShared = useArchiveShared();
  // The archetypes list is already loaded by the catalog, so this is a lookup,
  // not a fetch. It tells the publish flow whether the archetype this instance
  // runs on is shared.
  const { data: archetypes } = useArchetypes();
  const referencedArchetype = archetypes?.find((archetype) => archetype.id === instance.archetypeRef);
  const [publishError, setPublishError] = useState<string | null>(null);
  const [confirmPublishArchetype, setConfirmPublishArchetype] = useState(false);
  const [copyOpen, setCopyOpen] = useState(false);
  const [copyError, setCopyError] = useState<string | null>(null);
  const [confirmArchive, setConfirmArchive] = useState(false);
  const [archiveError, setArchiveError] = useState<string | null>(null);

  // A blink from the search autocomplete or a cross-pane jump: bring the row
  // into view so the highlight is actually seen. Without this the row can blink
  // somewhere below the fold and the eye finds nothing.
  useEffect(() => {
    if (!highlighted) return;
    cardRef.current?.scrollIntoView({ block: 'nearest', behavior: 'smooth' });
  }, [highlighted]);

  const handleOpenConfig = () => {
    onOpenConfig(instance.id, instance.archetypeRef, displayName);
  };

  // Creating a stream expands the card, so the new stream is visible where it
  // landed rather than hidden behind a collapsed section.
  const handleStreamCreated = (_stream: EventStream) => {
    setNamingStream(false);
    setExpanded(true);
  };

  // Opening a stream puts its instance on the roster: the roster is the live
  // surface, and a viewport opened from the catalog belongs there too.
  const handleOpenStream = async (stream: EventStream) => {
    await ensurePromoted();
    onOpenStream(stream);
  };

  const handlePromote = async () => {
    await ensurePromoted();
  };

  const handleUnpromote = async () => {
    if (!promoted) return;
    await entity.invoke('DeletePromoted', promoted.id);
  };

  // Archive the instance and everything referencing it: streams (tapes kept)
  // and the promoted entry. The confirmation modal gates this.
  const handleDeleteInstance = async () => {
    await entity.invoke('DeleteInstance', instance.id);
    setConfirmDelete(false);
  };

  // Publish to the shared catalog. A refusal is the server's answer, shown verbatim.
  const publishInstanceOnly = async (): Promise<boolean> => {
    const result = await publishInstance.mutateAsync(instance.id);
    if (!result.ok) {
      setPublishError(result.error ?? 'The instance could not be published.');
      return false;
    }
    return true;
  };

  // A shared instance whose archetype stayed private is unusable for everyone
  // else, so an unshared archetype turns the publish click into a question.
  const handlePublish = () => {
    if (referencedArchetype && referencedArchetype.isShared !== true) {
      setConfirmPublishArchetype(true);
      return;
    }
    void publishInstanceOnly();
  };

  // Instance first: a refusal there (client-scope pool references) leaves the
  // archetype private instead of sharing it for nothing.
  const handlePublishWithArchetype = async () => {
    setConfirmPublishArchetype(false);
    if (!(await publishInstanceOnly())) return;
    const result = await publishArchetype.mutateAsync(instance.archetypeRef);
    if (!result.ok) {
      setPublishError(
        `The instance was published, but its archetype could not be shared: ${result.error ?? 'unknown error'}. Publish it from the archetypes list.`,
      );
    }
  };

  // Copy into the caller's private store. The modal stays open and shows the
  // server's refusal, if any, so the user can act on it or cancel.
  const handleCopyToPrivate = async (copyArchetype: boolean) => {
    const result = await copyInstanceToPrivate.mutateAsync({ instanceId: instance.id, copyArchetype });
    if (!result.ok) {
      setCopyError(result.error ?? 'The instance could not be copied.');
      return;
    }
    setCopyOpen(false);
    setCopyError(null);
  };

  // Archive a shared instance. Admin-only; the button only renders when the
  // server stamped canArchive, and the server re-checks on the call.
  const handleConfirmArchive = async () => {
    const result = await archiveShared.mutateAsync({ kind: 'Instance', id: instance.id });
    if (!result.ok) {
      setArchiveError(result.error ?? 'The instance could not be archived.');
      return;
    }
    setConfirmArchive(false);
    setArchiveError(null);
  };

  // Header children that own their own gesture opt out of the toggle.
  const stopToggle = (event: MouseEvent) => event.stopPropagation();

  return (
    <div
      ref={cardRef}
      className={`instance-card${highlighted ? ' instance-card--highlighted' : ''}`}
    >
      <div
        className="instance-card-header"
        onClick={() => setExpanded(!expanded)}
        role="button"
        tabIndex={0}
        aria-expanded={expanded}
        onKeyDown={(event) => {
          if (event.key === 'Enter' || event.key === ' ') {
            event.preventDefault();
            setExpanded(!expanded);
          }
        }}
      >
        <span className="instance-card-caret" aria-hidden="true">
          {expanded ? <ChevronDown size={12} /> : <ChevronRight size={12} />}
        </span>

        {/* The name is the editable cell. Only the name text itself stops the
            header toggle, so a double-click enters rename while the empty space
            to its right still expands the row. A shared instance the caller
            cannot edit is not renamable. */}
        <span className="instance-card-name-cell">
          <span onClick={stopToggle}>
            {canEdit ? (
              <EditableName
                value={displayName}
                className="instance-card-name"
                tooltip="Double-click to rename"
                onCommit={(next) => {
                  void entity.invoke('RenameInstance', instance.id, next);
                }}
              />
            ) : (
              <span className="instance-card-name">{displayName}</span>
            )}
          </span>
        </span>

        {/* Description is descriptive text, not a control - it sits inside the
            header's click target, so clicking it opens the streams. An absent
            description shows nothing rather than a dash. */}
        <div className="instance-card-cell instance-card-description">
          {instance.description ?? ''}
        </div>

        <div className="instance-card-cell">
          {archetypeName && (
            <Badge tone="info" shape="tag" tooltip={`Archetype: ${archetypeName}`} className="instance-card-badge">
              {archetypeName}
            </Badge>
          )}
        </div>

        <div className="instance-card-cell">
          {isShared && <SharedBadge ownerName={instance.ownerName} />}
          {promoted && <PromotedBadge shape="tag" className="instance-card-badge" />}
          <ConfigIssueBadge issues={profileIssues ?? []} />
        </div>

        <div className="instance-card-actions" onClick={stopToggle}>
          {actions.promote && (
            <IconButton icon={promoted ? BookmarkMinus : BookmarkPlus} tooltip={promoted ? 'Un-promote' : 'Promote'} size={20} iconSize={13} onClick={promoted ? handleUnpromote : handlePromote} />
          )}
          {canEdit && (
            <IconButton icon={Settings} tooltip="Instance settings" size={20} iconSize={13} onClick={handleOpenConfig} />
          )}
          {isShared ? (
            <IconButton icon={Copy} tooltip="Copy to private" size={20} iconSize={13} disabled={copyInstanceToPrivate.isPending} onClick={() => setCopyOpen(true)} />
          ) : (
            <IconButton icon={Share2} tooltip="Publish to shared catalog" size={20} iconSize={13} disabled={publishInstance.isPending || publishArchetype.isPending} onClick={handlePublish} />
          )}
          {isShared
            ? actions.archive && canArchiveShared && (
                <IconButton icon={Archive} tooltip="Archive shared instance" size={20} iconSize={13} onClick={() => setConfirmArchive(true)} />
              )
            : actions.archive && (
                <IconButton icon={Trash2} tooltip="Archive instance" size={20} iconSize={13} onClick={() => setConfirmDelete(true)} />
              )}
          <IconButton icon={WorkflowIcon} tooltip="Jump to archetype" size={20} iconSize={13} onClick={onOpenArchetype} />
        </div>
      </div>

      {expanded && (
        <div className="instance-card-detail">
          <div className="instance-streams-header">
            <span className="instance-streams-title">Streams</span>
            <Button
              size="s"
              variant="ghost"
              icon={Plus}
              onClick={() => setNamingStream(true)}
              className="instance-streams-new"
            >
              New stream
            </Button>
          </div>
          {streams.length === 0 && (
            <span className="instance-streams-empty">No streams yet.</span>
          )}
          <GroupedStreamList
            instanceId={instance.id}
            registry={instance.streamFolders}
            streams={streams}
            renderRow={(stream) => (
              <StreamRow key={stream.id} stream={stream} folders={instance.streamFolders} onOpen={() => handleOpenStream(stream)} />
            )}
          />
        </div>
      )}

      <Modal
        open={confirmDelete}
        onClose={() => setConfirmDelete(false)}
        title="Archive instance"
        message={`Archive "${displayName}"? Its streams are archived and its roster entry removed. Event tapes are preserved on disk.`}
        buttons={[
          { label: 'Cancel', onClick: () => setConfirmDelete(false) },
          { label: 'Archive', tone: 'danger', onClick: () => void handleDeleteInstance() },
        ]}
      />

      <ArchiveSharedModal
        open={confirmArchive}
        kind="instance"
        name={displayName}
        isPending={archiveShared.isPending}
        error={archiveError}
        onCancel={() => {
          setConfirmArchive(false);
          setArchiveError(null);
        }}
        onConfirm={() => void handleConfirmArchive()}
      />

      <ShareErrorModal error={publishError} onClose={() => setPublishError(null)} />

      <Modal
        open={confirmPublishArchetype}
        onClose={() => setConfirmPublishArchetype(false)}
        title="Share the archetype too?"
        wide
        buttons={[
          { label: 'Cancel', onClick: () => setConfirmPublishArchetype(false) },
          { label: 'Share archetype & instance', tone: 'primary', onClick: () => void handlePublishWithArchetype() },
        ]}
      >
        <p className="modal-message">
          {displayName} runs on &ldquo;{referencedArchetype?.name ?? archetypeName ?? 'its archetype'}&rdquo;, which is not
          shared yet. Other people cannot open this instance without the archetype.
        </p>
      </Modal>

      <CopyToPrivateModal
        open={copyOpen}
        instanceName={displayName}
        isPending={copyInstanceToPrivate.isPending}
        error={copyError}
        onClose={() => {
          setCopyOpen(false);
          setCopyError(null);
        }}
        onConfirm={(copyArchetype) => void handleCopyToPrivate(copyArchetype)}
      />

      <NewStreamModal
        open={namingStream}
        onClose={() => setNamingStream(false)}
        instanceId={instance.id}
        projectId={newStreamProjectId}
        onCreated={handleStreamCreated}
      />
    </div>
  );
}
