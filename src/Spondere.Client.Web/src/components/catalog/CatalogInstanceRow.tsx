import { ChevronRight, ChevronDown, Plus, Settings, BookmarkPlus, BookmarkMinus, TriangleAlert, Trash2, WorkflowIcon } from 'lucide-react';
import { Tooltip } from '../ui/Tooltip';
import { IconButton } from '../ui/IconButton';
import { Badge } from '../ui/Badge';
import { useState } from 'react';
import { StreamRow } from '../roster/StreamRow';
import { useEnsurePromoted } from '../roster/useEnsurePromoted';
import { useHubs } from '../../connection/HubContext';
import { useInstanceProfileIssues } from '../../queries/useInstanceProfileIssues';
import { PromotedBadge } from '../ui/PromotedBadge';
import { Modal } from '../ui/Modal';
import type { Promoted, EventStream, Instance, ConfigIssueDto } from '../../types/wire';

interface CatalogInstanceRowProps {
  instance: Instance;
  promoted: Promoted | null;
  streams: EventStream[];
  onOpenStream: (stream: EventStream, promoted: Promoted) => void;
  onOpenConfig: (instanceId: string, archetypeId: string, title: string) => void;
  archetypeName?: string;
  onOpenArchetype?: () => void;
  highlighted?: boolean;
}

// Catalog instance element: framed row with a promoted badge, a promote/
// un-promote button, and the profile-validation warning. The catalog holds the
// instance, so open actions are always enabled; it promotes on demand.
export function CatalogInstanceRow({
  instance,
  promoted,
  streams,
  onOpenStream,
  onOpenConfig,
  archetypeName,
  onOpenArchetype,
  highlighted = false,
}: CatalogInstanceRowProps) {
  const { roster } = useHubs();
  const ensurePromoted = useEnsurePromoted(promoted, instance, roster);
  const { data: profileIssues } = useInstanceProfileIssues(instance.id);
  const [expanded, setExpanded] = useState(false);
  const [confirmDelete, setConfirmDelete] = useState(false);

  const displayName = instance.name ?? 'Unnamed instance';

  const handleOpenConfig = () => {
    onOpenConfig(instance.id, instance.archetypeRef, displayName);
  };

  const handleNewStream = async () => {
    const name = window.prompt('Stream name');
    if (!name) return;
    await roster.invoke('CreateStream', name, instance.id);
  };

  const handleOpenStream = async (stream: EventStream) => {
    const promotedEntry = await ensurePromoted();
    onOpenStream(stream, promotedEntry);
  };

  const handlePromote = async () => {
    await ensurePromoted();
  };

  const handleUnpromote = async () => {
    if (!promoted) return;
    await roster.invoke('DeletePromoted', promoted.id);
  };

  // Archive the instance and everything referencing it: streams (tapes kept)
  // and the promoted entry. The confirmation modal gates this.
  const handleDeleteInstance = async () => {
    await roster.invoke('DeleteInstance', instance.id);
    setConfirmDelete(false);
  };

  return (
    <div className={`instance-row instance-row--catalog${highlighted ? ' instance-row--highlighted' : ''}`}>
      <div className="instance-row-card">
        <div className="instance-row-main">
          <button className="instance-row-caret" onClick={() => setExpanded(!expanded)}>
            {expanded ? <ChevronDown size={10} /> : <ChevronRight size={10} />}
          </button>
          <div className="status-dot status-dot--lg status-dot--idle" />
          <button className="instance-row-name" onClick={() => setExpanded(!expanded)}>
            {displayName}
          </button>
          {archetypeName && (
            <Badge tone="info" shape="tag" tooltip={`Archetype: ${archetypeName}`} className="instance-row-badge">
              {archetypeName}
            </Badge>
          )}
          {profileIssues && profileIssues.length > 0 && (
            <ProfileIssueBadge issues={profileIssues} />
          )}
          {promoted && <PromotedBadge shape="tag" className="instance-row-badge" />}
        </div>
        <div className="instance-row-actions">
          <IconButton icon={promoted ? BookmarkMinus : BookmarkPlus} tooltip={promoted ? 'Un-promote' : 'Promote'} size={20} iconSize={13} onClick={promoted ? handleUnpromote : handlePromote} />
          <IconButton icon={Plus} tooltip="New stream" size={20} iconSize={13} onClick={handleNewStream} />
          <IconButton icon={Settings} tooltip="Instance settings" size={20} iconSize={13} onClick={handleOpenConfig} />
          <IconButton icon={Trash2} tooltip="Archive instance" size={20} iconSize={13} onClick={() => setConfirmDelete(true)} />
          <span className="instance-row-actions-divider" />
          <IconButton icon={WorkflowIcon} tooltip="Jump to archetype" size={20} iconSize={13} onClick={onOpenArchetype} />
        </div>
      </div>
      {expanded && (
        <div className="instance-row-streams">
          {streams.map((stream) => (
            <StreamRow key={stream.id} stream={stream} onOpen={() => handleOpenStream(stream)} />
          ))}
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
    </div>
  );
}

// Profile validation warning: the instance's stored profile has structural
// issues (e.g. an unconfigured model). The tooltip lists them.
function ProfileIssueBadge({ issues }: { issues: ConfigIssueDto[] }) {
  return (
    <Tooltip
      content={
        <ul className="instance-row-warning-list">
          {issues.map((issue) => (
            <li key={issue.key}>{issue.message}</li>
          ))}
        </ul>
      }
      side="top"
      contentClassName="instance-row-warning-tooltip"
    >
      <span className="instance-row-warning" aria-label={`${issues.length} profile issue(s)`}>
        <TriangleAlert size={12} />
      </span>
    </Tooltip>
  );
}
