import { Trash2 } from 'lucide-react';
import { IconButton } from '../ui/IconButton';
import { Badge } from '../ui/Badge';
import { RuntimeToggleButton } from '../ui/RuntimeToggleButton';
import type { EventStream } from '../../types/wire';
import { useHubs } from '../../connection/HubContext';
import { useStreamStatus, isActiveStatus } from '../../queries/useStreamStatus';
import { EditableName } from '../ui/EditableName';

interface StreamRowProps {
  stream: EventStream;
  onOpen: () => void;
}

export function StreamRow({ stream, onOpen }: StreamRowProps) {
  const { roster } = useHubs();
  const status = useStreamStatus(stream.id);

  const handleDelete = async () => {
    if (!window.confirm(`Archive "${stream.name}"? The event tape is preserved on disk.`)) return;
    await roster.invoke('DeleteStream', stream.id);
  };

  return (
    <div className="stream-row-card">
      <div className="stream-row-main">
        <EditableName
          value={stream.name}
          onCommit={(next) => roster.invoke('RenameStream', stream.id, next)}
          className="stream-row-name"
          onActivate={onOpen}
        />
        <Badge tone={isActiveStatus(status) ? 'info' : 'neutral'} shape="pill">
          {isActiveStatus(status) ? 'Running' : 'Idle'}
        </Badge>
      </div>
      <div className="stream-row-actions">
        <RuntimeToggleButton streamId={stream.id} />
        <IconButton icon={Trash2} tooltip="Archive stream" size={20} iconSize={12} onClick={handleDelete} />
      </div>
    </div>
  );
}
