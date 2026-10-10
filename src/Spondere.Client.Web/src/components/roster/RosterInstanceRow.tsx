import { ChevronRight, ChevronDown, Plus, Settings } from 'lucide-react';
import { IconButton } from '../ui/IconButton';
import { useState } from 'react';
import { StreamRow } from './StreamRow';
import { useEnsurePromoted } from './useEnsurePromoted';
import { useHubs } from '../../connection/HubContext';
import { useInstance } from '../../queries/useInstance';
import type { Promoted, EventStream } from '../../types/wire';

interface RosterInstanceRowProps {
  promoted: Promoted;
  streams: EventStream[];
  onOpenStream: (stream: EventStream, promoted: Promoted) => void;
  onOpenConfig: (instanceId: string, archetypeId: string, title: string) => void;
}

// Roster instance element: caret + status dot + name, the + (new stream) and
// gear (instance settings) actions, and the expandable stream list. The roster
// always has a promoted entry, so open actions are always enabled.
export function RosterInstanceRow({ promoted, streams, onOpenStream, onOpenConfig }: RosterInstanceRowProps) {
  const { roster } = useHubs();
  const { data: instance } = useInstance(promoted.instanceRef);
  const ensurePromoted = useEnsurePromoted(promoted, instance, roster);
  const [expanded, setExpanded] = useState(false);

  const displayName = promoted.display.name ?? instance?.name ?? 'Unnamed instance';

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

  return (
    <div className="instance-row">
      <div className="instance-row-card">
        <div className="instance-row-main">
          <button className="instance-row-caret" onClick={() => setExpanded(!expanded)}>
            {expanded ? <ChevronDown size={10} /> : <ChevronRight size={10} />}
          </button>
          <div className="status-dot status-dot--lg status-dot--idle" />
          <button className="instance-row-name" onClick={() => setExpanded(!expanded)}>
            {displayName}
          </button>
        </div>
        <div className="instance-row-actions">
          <IconButton icon={Plus} tooltip="New stream" size={20} iconSize={13} onClick={handleNewStream} disabled={!instance} />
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
    </div>
  );
}
