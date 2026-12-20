import { FolderInput, Archive, Pencil } from 'lucide-react';
import { Badge } from '../ui/Badge';
import { Modal } from '../ui/Modal';
import { OverflowMenu } from '../ui/OverflowMenu';
import { FolderPicker } from './FolderPicker';
import { RuntimeToggleButton } from '../ui/RuntimeToggleButton';
import { StaleRuntimeBadge } from '../viewport/StaleRuntimeBadge';
import type { EventStream } from '../../types/entities';
import { useHubs } from '../../connection/HubContext';
import { useStreamStatus, isActiveStatus, isHeldStatus } from '../../queries/useStreamStatus';
import { EditableName } from '../ui/EditableName';
import { useState } from 'react';
import { formatStreamTime } from '../../lib/formatStreamTime';
import { useNow } from '../../lib/useNow';
import { moveStreamsToFolder } from '../../lib/streamMove';
import { cx } from '../../lib/cx';

interface StreamRowProps {
  stream: EventStream;
  onOpen: () => void;
  // The owning instance's folder registry, for the move-to-folder picker.
  folders: string[];
  // Selection mode (roster only). Both are set together or not at all; when
  // set, the row renders a checkbox at its leading edge. Unset renders no
  // checkbox (catalog/projects surfaces).
  selected?: boolean;
  onToggleSelected?: (id: string) => void;
}

export function StreamRow({ stream, onOpen, folders, selected, onToggleSelected }: StreamRowProps) {
  const { entity } = useHubs();
  const status = useStreamStatus(stream.id);
  const [confirmArchive, setConfirmArchive] = useState(false);
  const [pickingFolder, setPickingFolder] = useState(false);
  const [pickerError, setPickerError] = useState<string | null>(null);
  const [renameToken, setRenameToken] = useState(0);

  const selectionActive = onToggleSelected !== undefined;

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

  const handleMoveToFolder = async (folder: string | null) => {
    try {
      const result = await moveStreamsToFolder(
        folders,
        [stream.id],
        folder,
        (name) => entity.invoke('AddStreamFolder', stream.instanceRef, name),
        (id, target) => entity.invoke('SetStreamFolder', id, target),
      );
      if (result.failed.length > 0) {
        // The folder may have been deleted in another browser. Keep the picker
        // open with the failure visible instead of failing silently.
        setPickerError('Could not file the stream under that folder. It may have been deleted.');
        return;
      }
      setPickingFolder(false);
      setPickerError(null);
    } catch {
      setPickerError('Could not file the stream under that folder.');
    }
  };

  return (
    <div className={cx('stream-row-card', selected && 'stream-row-card--selected')}>
      {selectionActive && (
        <label className="checkbox-input stream-row-check">
          <input
            type="checkbox"
            checked={selected ?? false}
            onChange={() => onToggleSelected(stream.id)}
            aria-label={`Select ${stream.name}`}
          />
        </label>
      )}
      <div className="stream-row-main">
        <EditableName
          value={stream.name}
          onCommit={(next) => entity.invoke('RenameStream', stream.id, next)}
          className="stream-row-name"
          onActivate={onOpen}
          editRequestToken={renameToken}
        />
        {time && <span className="stream-row-time">{time}</span>}
        <Badge tone={isHeldStatus(status) ? 'danger' : isActiveStatus(status) ? 'info' : 'neutral'} shape="pill">
          {isHeldStatus(status) ? 'Held' : isActiveStatus(status) ? 'Running' : 'Idle'}
        </Badge>
      </div>
      <div className="stream-row-actions">
        <StaleRuntimeBadge streamId={stream.id} iconOnly />
        <RuntimeToggleButton streamId={stream.id} />
        <OverflowMenu
          label="Action"
          items={[
            { label: 'Rename…', icon: Pencil, onSelect: () => setRenameToken((token) => token + 1) },
            { label: 'Move to folder…', icon: FolderInput, onSelect: () => { setPickerError(null); setPickingFolder(true); } },
            { label: 'Archive', icon: Archive, danger: true, onSelect: () => setConfirmArchive(true) },
          ]}
        />
        {pickingFolder && (
          <FolderPicker
            folders={folders}
            onCommit={(folder) => void handleMoveToFolder(folder)}
            onClose={() => { setPickingFolder(false); setPickerError(null); }}
            error={pickerError}
          />
        )}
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
