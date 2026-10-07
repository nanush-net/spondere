import { X } from 'lucide-react';
import { Tooltip, TooltipTrigger, TooltipPortal, TooltipContent, TooltipArrow } from '@radix-ui/react-tooltip';
import type { EventStream } from '../../types/wire';
import { useHubs } from '../../connection/HubContext';
import { EditableStreamName } from '../ui/EditableStreamName';

interface StreamRowProps {
  stream: EventStream;
  onOpen: () => void;
}

export function StreamRow({ stream, onOpen }: StreamRowProps) {
  const { roster } = useHubs();

  const handleDelete = async () => {
    if (!window.confirm(`Archive "${stream.name}"? The event tape is preserved on disk.`)) return;
    await roster.invoke('DeleteStream', stream.id);
  };

  return (
    <div className="stream-row-card">
      <div className="stream-row-main">
        <div className="status-dot" />
        <EditableStreamName
          streamId={stream.id}
          name={stream.name}
          className="stream-row-name"
          onActivate={onOpen}
        />
      </div>
      <div className="stream-row-actions">
        <Tooltip>
          <TooltipTrigger asChild>
            <button className="stream-row-action-btn" onClick={handleDelete}>
              <X size={12} />
            </button>
          </TooltipTrigger>
          <TooltipPortal>
            <TooltipContent className="spondere-tooltip-content" side="top" sideOffset={4}>
              Archive stream
              <TooltipArrow className="spondere-tooltip-arrow" />
            </TooltipContent>
          </TooltipPortal>
        </Tooltip>
      </div>
    </div>
  );
}
