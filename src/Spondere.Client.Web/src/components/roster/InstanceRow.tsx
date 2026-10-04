import { ChevronRight, ChevronDown, Plus, Settings } from 'lucide-react';
import { Tooltip, TooltipTrigger, TooltipPortal, TooltipContent, TooltipArrow } from '@radix-ui/react-tooltip';
import { useState } from 'react';
import type { MockInstance, MockStream } from '../../mock/data';
import { StreamRow } from './StreamRow';

interface InstanceRowProps {
  instance: MockInstance;
}

export function InstanceRow({ instance }: InstanceRowProps) {
  const [expanded, setExpanded] = useState(instance.isExpanded);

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
          <div
            className={`status-dot status-dot--lg ${instance.isRunning ? 'status-dot--running' : 'status-dot--idle'}`}
          />
          <button
            className="instance-row-name"
            onClick={() => setExpanded(!expanded)}
          >
            {instance.name}
          </button>
        </div>
        <div className="instance-row-actions">
          <Tooltip>
            <TooltipTrigger asChild>
              <button className="instance-row-action-btn">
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
          {instance.streams.map((stream: MockStream) => (
            <StreamRow key={stream.id} stream={stream} />
          ))}
        </div>
      )}
    </div>
  );
}