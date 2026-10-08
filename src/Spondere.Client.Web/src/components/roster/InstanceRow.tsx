import { ChevronRight, ChevronDown, Plus, Settings, BookmarkPlus, BookmarkMinus, TriangleAlert, Trash2 } from 'lucide-react';
import { Tooltip, TooltipTrigger, TooltipPortal, TooltipContent, TooltipArrow } from '@radix-ui/react-tooltip';
import { useState } from 'react';
import { StreamRow } from './StreamRow';
import type { Promoted, EventStream, Instance, ConfigIssueDto } from '../../types/wire';
import { useHubs } from '../../connection/HubContext';
import { useInstance } from '../../queries/useInstance';
import { useInstanceProfileIssues } from '../../queries/useInstanceProfileIssues';
import { PromotedBadge } from '../ui/PromotedBadge';
import { Modal } from '../ui/Modal';

interface InstanceRowProps {
  promoted: Promoted | null;
  streams: EventStream[];
  onOpenStream: (stream: EventStream, promoted: Promoted) => void;
  onOpenConfig: (instanceId: string, archetypeId: string, title: string) => void;
  // The catalog already holds the instance; the roster fetches it by the
  // promoted ref. When omitted, the row looks it up.
  instance?: Instance;
  variant?: 'roster' | 'catalog';
  // Catalog only: the archetype's name as a chip right of the instance name,
  // which navigates to that archetype. Absent in the roster.
  archetypeName?: string;
  onOpenArchetype?: () => void;
  highlighted?: boolean;
}

// The shared instance element: caret + status dot + name, the + (new stream)
// and gear (instance settings) actions, and the expandable stream list. Used by
// both the roster and the catalog. The catalog variant adds a frame, a promoted
// badge, a promote button, and the profile-validation warning.
export function InstanceRow({
  promoted,
  streams,
  onOpenStream,
  onOpenConfig,
  instance: instanceProp,
  variant = 'roster',
  archetypeName,
  onOpenArchetype,
  highlighted = false,
}: InstanceRowProps) {
  const { roster } = useHubs();
  const { data: fetchedInstance } = useInstance(instanceProp ? '' : (promoted?.instanceRef ?? ''));
  const instance = instanceProp ?? fetchedInstance;

  const isCatalog = variant === 'catalog';
  const { data: profileIssues } = useInstanceProfileIssues(isCatalog && instance ? instance.id : '');

  const [expanded, setExpanded] = useState(false);
  const [confirmDelete, setConfirmDelete] = useState(false);

  const displayName = promoted?.display.name ?? instance?.name ?? 'Unnamed instance';

  // The viewport header needs a promoted entry. Roster rows are already
  // promoted; catalog rows promote on demand (same as the + / open actions).
  const ensurePromoted = async (): Promise<Promoted> => {
    if (promoted) return promoted;
    return await roster.invoke<Promoted>('CreatePromoted', instance!.id, displayName);
  };

  const handleOpenConfig = () => {
    if (instance) onOpenConfig(instance.id, instance.archetypeRef, displayName);
  };

  const handleNewStream = async () => {
    if (!instance) return;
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
    if (!instance) return;
    await roster.invoke('DeleteInstance', instance.id);
    setConfirmDelete(false);
  };

  return (
    <div
      className={`instance-row${isCatalog ? ' instance-row--catalog' : ''}${
        highlighted ? ' instance-row--highlighted' : ''
      }`}
    >
      <div className="instance-row-card">
        <div className="instance-row-main">
          <button
            className="instance-row-caret"
            onClick={() => setExpanded(!expanded)}
          >
            {expanded ? <ChevronDown size={10} /> : <ChevronRight size={10} />}
          </button>
          <div className="status-dot status-dot--lg status-dot--idle" />
          <button
            className="instance-row-name"
            onClick={() => setExpanded(!expanded)}
          >
            {displayName}
          </button>
          {isCatalog && archetypeName && (
            <button
              className="instance-row-archetype"
              onClick={onOpenArchetype}
              title={`Archetype: ${archetypeName}`}
            >
              {archetypeName}
            </button>
          )}
          {isCatalog && profileIssues && profileIssues.length > 0 && (
            <ProfileIssueBadge issues={profileIssues} />
          )}
          {isCatalog && promoted && <PromotedBadge />}
        </div>
        <div className="instance-row-actions">
          {isCatalog && (
            <Tooltip>
              <TooltipTrigger asChild>
                <button
                  className="instance-row-action-btn"
                  onClick={promoted ? handleUnpromote : handlePromote}
                  disabled={!instance}
                >
                  {promoted ? <BookmarkMinus size={13} /> : <BookmarkPlus size={13} />}
                </button>
              </TooltipTrigger>
              <TooltipPortal>
                <TooltipContent className="spondere-tooltip-content" side="top" sideOffset={4}>
                  {promoted ? 'Un-promote' : 'Promote'}
                  <TooltipArrow className="spondere-tooltip-arrow" />
                </TooltipContent>
              </TooltipPortal>
            </Tooltip>
          )}
          <Tooltip>
            <TooltipTrigger asChild>
              <button
                  className="instance-row-action-btn"
                  onClick={handleNewStream}
                  disabled={!instance}
              >
                <Plus size={13} />
              </button>
            </TooltipTrigger>
            <TooltipPortal>
              <TooltipContent className="spondere-tooltip-content" side="top" sideOffset={4}>
                New stream
                <TooltipArrow className="spondere-tooltip-arrow" />
              </TooltipContent>
            </TooltipPortal>
          </Tooltip>
          <Tooltip>
            <TooltipTrigger asChild>
              <button
                className="instance-row-action-btn"
                onClick={handleOpenConfig}
                disabled={!instance}
              >
                <Settings size={13} />
              </button>
            </TooltipTrigger>
            <TooltipPortal>
              <TooltipContent className="spondere-tooltip-content" side="top" sideOffset={4}>
                Instance settings
                <TooltipArrow className="spondere-tooltip-arrow" />
              </TooltipContent>
            </TooltipPortal>
          </Tooltip>
          {isCatalog && (
            <Tooltip>
              <TooltipTrigger asChild>
                <button
                  className="instance-row-action-btn"
                  onClick={() => setConfirmDelete(true)}
                  disabled={!instance}
                >
                  <Trash2 size={13} />
                </button>
              </TooltipTrigger>
              <TooltipPortal>
                <TooltipContent className="spondere-tooltip-content" side="top" sideOffset={4}>
                  Archive instance
                  <TooltipArrow className="spondere-tooltip-arrow" />
                </TooltipContent>
              </TooltipPortal>
            </Tooltip>
          )}
        </div>
      </div>
      {expanded && (
        <div className="instance-row-streams">
          {streams.map((stream) => (
            <StreamRow
              key={stream.id}
              stream={stream}
              onOpen={() => handleOpenStream(stream)}
            />
          ))}
        </div>
      )}
      <Modal
        open={confirmDelete}
        onClose={() => setConfirmDelete(false)}
        title="Archive instance"
        message={`Archive "${displayName}"? Its streams are archived and its roster entry removed. Event tapes are preserved on disk.`}
        confirmLabel="Archive"
        onConfirm={() => void handleDeleteInstance()}
      />
    </div>
  );
}

// Profile validation warning (catalog): the instance's stored profile has
// structural issues (e.g. an unconfigured model). The tooltip lists them.
function ProfileIssueBadge({ issues }: { issues: ConfigIssueDto[] }) {
  return (
    <Tooltip>
      <TooltipTrigger asChild>
        <span className="instance-row-warning" aria-label={`${issues.length} profile issue(s)`}>
          <TriangleAlert size={12} />
        </span>
      </TooltipTrigger>
      <TooltipPortal>
        <TooltipContent
          className="spondere-tooltip-content instance-row-warning-tooltip"
          side="top"
          sideOffset={4}
        >
          <ul className="instance-row-warning-list">
            {issues.map((issue) => (
              <li key={issue.key}>{issue.message}</li>
            ))}
          </ul>
          <TooltipArrow className="spondere-tooltip-arrow" />
        </TooltipContent>
      </TooltipPortal>
    </Tooltip>
  );
}
