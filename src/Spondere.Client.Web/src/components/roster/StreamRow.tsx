import { Trash2 } from 'lucide-react';
import { IconButton } from '../ui/IconButton';
import { Badge } from '../ui/Badge';
import { Modal } from '../ui/Modal';
import { RuntimeToggleButton } from '../ui/RuntimeToggleButton';
import { StaleRuntimeBadge } from '../viewport/StaleRuntimeBadge';
import type { EventStream } from '../../types/entities';
import { useHubs } from '../../connection/HubContext';
import { useStreamStatus, isActiveStatus, isHeldStatus } from '../../queries/useStreamStatus';
import { EditableName } from '../ui/EditableName';
import { useState } from 'react';
import { formatStreamTime } from '../../lib/formatStreamTime';
import { useNow } from '../../lib/useNow';

interface StreamRowProps {
  stream: EventStream;
  onOpen: () => void;
}

export function StreamRow({ stream, onOpen }: StreamRowProps) {
  const { entity } = useHubs();
  const status = useStreamStatus(stream.id);
  const [confirmArchive, setConfirmArchive] = useState(false);

  // The age of the stream's last event, read off the roster entry the row was
  // handed. The ticker keeps an idle label aging rather than freezing at mount.
  const now = useNow();
  const time = formatStreamTime(stream.lastEventDateTime ?? null, now);

  // Archiving moves the stream and its tape to the archive folder, so the
  // confirmation says the record is kept rather than deleted.
  const handleArchive = async () => {
    setConfirmArchive(false);
    await entity.invoke('ArchiveStream', stream.id);
  };

  return (
    <div className="stream-row-card">
      <div className="stream-row-main">
        <EditableName
          value={stream.name}
          onCommit={(next) => entity.invoke('RenameStream', stream.id, next)}
          className="stream-row-name"
          onActivate={onOpen}
        />
        {time && <span className="stream-row-time">{time}</span>}
        <Badge tone={isHeldStatus(status) ? 'danger' : isActiveStatus(status) ? 'info' : 'neutral'} shape="pill">
          {isHeldStatus(status) ? 'Held' : isActiveStatus(status) ? 'Running' : 'Idle'}
        </Badge>
      </div>
      <div className="stream-row-actions">
        <StaleRuntimeBadge streamId={stream.id} iconOnly />
        <RuntimeToggleButton streamId={stream.id} />
        <IconButton icon={Trash2} tooltip="Archive stream" size={20} iconSize={12} onClick={() => setConfirmArchive(true)} />
      </div>

      <Modal
        open={confirmArchive}
        onClose={() => setConfirmArchive(false)}
        title="Archive stream"
        message={`Archive "${stream.name}"? The stream and its event tape move to the archive folder.`}
        buttons={[
          { label: 'Cancel', onClick: () => setConfirmArchive(false) },
          { label: 'Archive', tone: 'danger', onClick: () => void handleArchive() },
        ]}
      />
    </div>
  );
}
