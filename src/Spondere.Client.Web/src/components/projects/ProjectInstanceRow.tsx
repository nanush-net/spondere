import { useState, type MouseEvent } from 'react';
import { ChevronDown, ChevronRight, Plus, Settings } from 'lucide-react';
import { Badge } from '../ui/Badge';
import { IconButton } from '../ui/IconButton';
import { NewStreamModal } from '../roster/NewStreamModal';
import { StreamRow } from '../roster/StreamRow';
import { GroupedStreamList } from '../roster/GroupedStreamList';
import { useStreamStatuses, isActiveStatus, isHeldStatus } from '../../queries/useStreamStatus';
import type { EventStream, Instance } from '../../types/entities';

interface ProjectInstanceRowProps {
  // The project this instance is listed under. It fixes the project a new stream
  // is filed in, so the modal asks for a name and nothing else.
  projectId: string;
  instance: Instance | undefined;
  streams: EventStream[];
  onOpenStream: (stream: EventStream) => void;
  onOpenConfig: (instanceId: string, archetypeId: string, title: string) => void;
}

// One instance inside a project: the same row the roster uses, one level in. It
// expands to the project's streams that run on it, which are the only streams it
// can have here - a project reaches an instance through a stream, never directly.
//
// The row reports running while any of its streams has a run in flight, the same
// rule the roster's instance row follows: an instance has no run of its own.
export function ProjectInstanceRow({
  projectId,
  instance,
  streams,
  onOpenStream,
  onOpenConfig,
}: ProjectInstanceRowProps) {
  const statuses = useStreamStatuses();
  const [expanded, setExpanded] = useState(false);
  const [namingStream, setNamingStream] = useState(false);

  const displayName = instance?.name ?? 'Unnamed instance';
  const isRunning = streams.some((stream) => isActiveStatus(statuses[stream.id] ?? null));
  const isHeld = streams.some((stream) => isHeldStatus(statuses[stream.id] ?? null));

  const handleOpenConfig = () => {
    if (instance) onOpenConfig(instance.id, instance.archetypeRef, displayName);
  };

  // The stream is created on this instance and in this project, so the modal opens
  // straight onto the name. The push from the create lands it in the roster cache,
  // which is where this pane reads its streams from.
  const handleStreamCreated = (stream: EventStream) => {
    setNamingStream(false);
    onOpenStream(stream);
  };

  // Children that own their own gesture opt out of the card's toggle.
  const stopToggle = (event: MouseEvent) => event.stopPropagation();

  return (
    <div className="instance-row">
      <div
        className="instance-row-card"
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
        <div className="instance-row-main">
          <span className="instance-row-caret" aria-hidden="true">
            {expanded ? <ChevronDown size={10} /> : <ChevronRight size={10} />}
          </span>
          <span className="instance-row-name">{displayName}</span>
          <Badge tone={isHeld ? 'danger' : isRunning ? 'info' : 'neutral'} shape="pill" className="instance-row-badge">
            {isHeld ? 'Held' : isRunning ? 'Running' : 'Idle'}
          </Badge>
        </div>
        <div className="instance-row-actions" onClick={stopToggle}>
          <IconButton
            icon={Plus}
            tooltip="New stream"
            size={20}
            iconSize={13}
            onClick={() => setNamingStream(true)}
            disabled={!instance}
          />
          <IconButton
            icon={Settings}
            tooltip="Instance settings"
            size={20}
            iconSize={13}
            onClick={handleOpenConfig}
            disabled={!instance}
          />
        </div>
      </div>

      {expanded && (
        <div className="instance-row-streams">
          <GroupedStreamList
            instanceId={instance?.id ?? streams[0]?.instanceRef ?? ''}
            registry={instance?.streamFolders ?? []}
            streams={streams}
            renderRow={(stream) => (
              <StreamRow
                key={stream.id}
                stream={stream}
                folders={instance?.streamFolders ?? []}
                onOpen={() => onOpenStream(stream)}
              />
            )}
          />
        </div>
      )}

      <NewStreamModal
        open={namingStream}
        onClose={() => setNamingStream(false)}
        instanceId={instance?.id ?? ''}
        projectId={projectId}
        onCreated={handleStreamCreated}
      />
    </div>
  );
}
