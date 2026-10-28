import { ChevronRight, ChevronDown, Plus, Settings } from 'lucide-react';
import { IconButton } from '../ui/IconButton';
import { Badge } from '../ui/Badge';
import { InputModal } from '../ui/InputModal';
import { useState, type MouseEvent } from 'react';
import { StreamRow } from './StreamRow';
import { useEnsurePromoted } from './useEnsurePromoted';
import { useHubs } from '../../connection/HubContext';
import { useInstance } from '../../queries/useInstance';
import { useStreamStatuses, isActiveStatus } from '../../queries/useStreamStatus';
import type { Promoted, EventStream } from '../../types/wire';

interface RosterInstanceRowProps {
  promoted: Promoted;
  streams: EventStream[];
  onOpenStream: (stream: EventStream, promoted: Promoted) => void;
  onOpenConfig: (instanceId: string, archetypeId: string, title: string) => void;
}

// Roster instance element: caret + name + run badge, the + (new stream) and
// gear (instance settings) actions, and the expandable stream list. The roster
// always has a promoted entry, so open actions are always enabled.
//
// The card is the whole click target: anywhere on it - the caret, the name, or
// the empty space between the name and the actions - expands or collapses the
// stream list. Interactive children stop propagation so they do their own job
// instead. Same arrangement as the catalog's instance card.
//
// An instance has no run of its own: it runs through its streams, so the row
// reports running while any of its streams has a run in flight. The status cache
// is filled by the always-mounted status bar.
export function RosterInstanceRow({ promoted, streams, onOpenStream, onOpenConfig }: RosterInstanceRowProps) {
  const { roster } = useHubs();
  const { data: instance } = useInstance(promoted.instanceRef);
  const statuses = useStreamStatuses();
  const ensurePromoted = useEnsurePromoted(promoted, instance, roster);
  const [expanded, setExpanded] = useState(false);
  const [namingStream, setNamingStream] = useState(false);

  const displayName = instance?.name ?? 'Unnamed instance';
  const isRunning = streams.some((stream) => isActiveStatus(statuses[stream.id] ?? null));

  const handleOpenConfig = () => {
    if (instance) onOpenConfig(instance.id, instance.archetypeRef, displayName);
  };

  // The new stream's name is the only thing the create call needs, so the modal
  // collects it and the submit creates. Cancel closes without creating.
  const handleCreateStream = async (name: string) => {
    if (!instance) return;
    setNamingStream(false);
    await roster.invoke('CreateStream', name, instance.id);
  };

  const handleOpenStream = async (stream: EventStream) => {
    const promotedEntry = await ensurePromoted();
    onOpenStream(stream, promotedEntry);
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
          <Badge tone={isRunning ? 'info' : 'neutral'} shape="pill" className="instance-row-badge">
            {isRunning ? 'Running' : 'Idle'}
          </Badge>
        </div>
        <div className="instance-row-actions" onClick={stopToggle}>
          <IconButton icon={Plus} tooltip="New stream" size={20} iconSize={13} onClick={() => setNamingStream(true)} disabled={!instance} />
          <IconButton icon={Settings} tooltip="Instance settings" size={20} iconSize={13} onClick={handleOpenConfig} disabled={!instance} />
        </div>
      </div>
      {expanded && (
        <div className="instance-row-streams">
          {streams.map((stream) => (
            <StreamRow key={stream.id} stream={stream} onOpen={() => handleOpenStream(stream)} />
          ))}
        </div>
      )}

      <InputModal
        open={namingStream}
        onClose={() => setNamingStream(false)}
        title="New stream"
        label="Stream name"
        submitLabel="Create"
        onSubmit={(name) => void handleCreateStream(name)}
      />
    </div>
  );
}
