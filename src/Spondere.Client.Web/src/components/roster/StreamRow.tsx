import { X } from 'lucide-react';
import { Tooltip, TooltipTrigger, TooltipPortal, TooltipContent, TooltipArrow } from '@radix-ui/react-tooltip';
import type { MockStream } from '../../mock/data';
import { streamStatusColors } from '../../mock/data';

interface StreamRowProps {
  stream: MockStream;
}

export function StreamRow({ stream }: StreamRowProps) {
  return (
    <div className={`stream-row-card ${stream.isActive ? 'stream-row-card-active' : ''}`}>
      <div className="stream-row-main">
        <div
          className="status-dot"
          style={{ background: streamStatusColors[stream.status] }}
        />
        <button className="stream-row-name">
          {stream.name}
        </button>
      </div>
      <div className="stream-row-actions">
        <Tooltip>
          <TooltipTrigger asChild>
            <button className="stream-row-action-btn">
              <X size={12} />
            </button>
          </TooltipTrigger>
          <TooltipPortal>
            <TooltipContent className="spondere-tooltip-content" side="top" sideOffset={4}>
              Close stream
              <TooltipArrow className="spondere-tooltip-arrow" />
            </TooltipContent>
          </TooltipPortal>
        </Tooltip>
      </div>
    </div>
  );
}