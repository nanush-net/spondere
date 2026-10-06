import { ChevronRight, ChevronDown, Plus, Settings } from 'lucide-react';
import { Tooltip, TooltipTrigger, TooltipPortal, TooltipContent, TooltipArrow } from '@radix-ui/react-tooltip';
import { useState } from 'react';
import { StreamRow } from './StreamRow';
import type { Promoted, EventStream } from '../../types/wire';
import { useHubs } from '../../connection/HubContext';

interface InstanceRowProps {
  promoted: Promoted;
  streams: EventStream[];
  onOpenStream: (stream: EventStream, promoted: Promoted) => void;
}

export function InstanceRow({ promoted, streams, onOpenStream }: InstanceRowProps) {
  const { roster } = useHubs();
  const [expanded, setExpanded] = useState(false);

  const handleCreateStream = async () => {
    const name = window.prompt('Stream name');
    if (!name) return;
    await roster.invoke('CreateStream', name, promoted.instanceRef);
  };

  return (
    <div className="instance-row">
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
            {promoted.display.name}
          </button>
        </div>
        <div className="instance-row-actions">
          <Tooltip>
            <TooltipTrigger asChild>
              <button
                  className="instance-row-action-btn"
                  onClick={handleCreateStream}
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
              <button className="instance-row-action-btn">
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
        </div>
      </div>
      {expanded && (
        <div className="instance-row-streams">
          {streams.map((stream) => (
            <StreamRow
              key={stream.id}
              stream={stream}
              onOpen={() => onOpenStream(stream, promoted)}
            />
          ))}
        </div>
      )}
    </div>
  );
}