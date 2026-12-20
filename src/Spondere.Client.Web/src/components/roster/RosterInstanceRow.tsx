import { Archive, ChevronRight, ChevronDown, Plus, Settings, FolderPlus, FolderInput, ListChecks, Check, X } from 'lucide-react';
import { IconButton } from '../ui/IconButton';
import { Badge } from '../ui/Badge';
import { Modal } from '../ui/Modal';
import { OverflowMenu } from '../ui/OverflowMenu';
import { FolderPicker } from './FolderPicker';
import { GroupedStreamList } from './GroupedStreamList';
import { NewFolderModal } from './FolderModals';
import { useState, type MouseEvent } from 'react';
import { NewStreamModal } from './NewStreamModal';
import { StreamRow } from './StreamRow';
import { useInstance } from '../../queries/useInstance';
import { useStreamStatuses, isActiveStatus, isHeldStatus } from '../../queries/useStreamStatus';
import { useHubs } from '../../connection/HubContext';
import { moveStreamsToFolder } from '../../lib/streamMove';
import type { Promoted, EventStream } from '../../types/entities';

interface RosterInstanceRowProps {
  promoted: Promoted;
  streams: EventStream[];
  onOpenStream: (stream: EventStream) => void;
  onOpenConfig: (instanceId: string, archetypeId: string, title: string) => void;
}

// Roster instance element: caret + name + run badge, the + (new stream), gear
// (instance settings) and ... (instance actions) buttons, and the expandable
// stream list. The roster always has a promoted entry, so open actions are
// always enabled.
//
// The card is the whole click target: anywhere on it - the caret, the name, or
// the empty space between the name and the actions - expands or collapses the
// stream list. Interactive children stop propagation so they do their own job
// instead. Same arrangement as the catalog's instance card.
//
// Selection mode is per card: entering it (via the ... menu) puts a checkbox on
// this card's stream rows and shows a selection bar between the card and the
// list. Two instances never share a selection.
//
// An instance has no run of its own: it runs through its streams, so the row
// reports running while any of its streams has a run in flight. The status cache
// is filled by the always-mounted status bar.
export function RosterInstanceRow({ promoted, streams, onOpenStream, onOpenConfig }: RosterInstanceRowProps) {
  const { entity } = useHubs();
  const { data: instance } = useInstance(promoted.instanceRef);
  const statuses = useStreamStatuses();
  const [expanded, setExpanded] = useState(false);
  const [namingStream, setNamingStream] = useState(false);
  const [selectionMode, setSelectionMode] = useState(false);
  const [selectedIds, setSelectedIds] = useState<ReadonlySet<string>>(() => new Set());
  const [bulkPickerOpen, setBulkPickerOpen] = useState(false);
  const [bulkPickerError, setBulkPickerError] = useState<string | null>(null);
  const [confirmBulkArchive, setConfirmBulkArchive] = useState(false);
  const [bulkArchiveFailed, setBulkArchiveFailed] = useState<string[] | null>(null);
  const [bulkBusy, setBulkBusy] = useState(false);
  const [newFolderOpen, setNewFolderOpen] = useState(false);

  const displayName = instance?.name ?? 'Unnamed instance';
  const folders = instance?.streamFolders ?? [];
  const isRunning = streams.some((stream) => isActiveStatus(statuses[stream.id] ?? null));
  const isHeld = streams.some((stream) => isHeldStatus(statuses[stream.id] ?? null));

  // Selection is read against the current stream list, so ids of streams that
  // disappeared (archived, unfiled elsewhere) are ignored without bookkeeping.
  const selectedStreams = streams.filter((stream) => selectedIds.has(stream.id));
  const selectedCount = selectedStreams.length;

  const expand = (value: boolean) => setExpanded(value);

  const enterSelection = () => {
    setExpanded(true);
    setSelectionMode(true);
  };

  const exitSelection = () => {
    setSelectionMode(false);
    setSelectedIds(new Set());
    setBulkPickerOpen(false);
    setBulkPickerError(null);
  };

  const toggleSelected = (id: string) => {
    setSelectedIds((previous) => {
      const next = new Set(previous);
      if (next.has(id)) next.delete(id);
      else next.add(id);
      return next;
    });
  };

  const handleOpenConfig = () => {
    if (instance) onOpenConfig(instance.id, instance.archetypeRef, displayName);
  };

  // The stream is created in a project the user picks, so the modal collects the
  // project and the name. The push from the create lands it in the roster cache.
  const handleStreamCreated = (stream: EventStream) => {
    setNamingStream(false);
    onOpenStream(stream);
  };

  // Bulk archive mirrors single-stream archive: no run check, one confirmation
  // for the batch. Failures keep the modal open; successes drop out of the
  // selection; the whole set leaving the roster exits selection mode.
  const handleBulkArchive = async () => {
    setBulkBusy(true);
    const failed: EventStream[] = [];
    for (const stream of selectedStreams) {
      try {
        await entity.invoke('ArchiveStream', stream.id);
      } catch {
        failed.push(stream);
      }
    }
    setBulkBusy(false);
    setBulkArchiveFailed(failed.length > 0 ? failed.map((stream) => stream.name) : null);
    setSelectedIds(new Set(failed.map((stream) => stream.id)));
    if (failed.length === 0) {
      setConfirmBulkArchive(false);
      exitSelection();
    }
  };

  const closeBulkArchive = () => {
    setConfirmBulkArchive(false);
    setBulkArchiveFailed(null);
  };

  const handleBulkMove = async (folder: string | null) => {
    try {
      const result = await moveStreamsToFolder(
        folders,
        selectedStreams.map((stream) => stream.id),
        folder,
        (name) => entity.invoke('AddStreamFolder', promoted.instanceRef, name),
        (id, target) => entity.invoke('SetStreamFolder', id, target),
      );
      if (result.failed.length === 0) {
        setBulkPickerOpen(false);
        setBulkPickerError(null);
        exitSelection();
        return;
      }
      setSelectedIds(new Set(result.failed));
      const failedNames = streams
        .filter((stream) => result.failed.includes(stream.id))
        .map((stream) => stream.name);
      setBulkPickerError(`Could not move: ${failedNames.join(', ')}`);
    } catch {
      setBulkPickerError('Could not move the selected streams.');
    }
  };

  // Children that own their own gesture opt out of the card's toggle.
  const stopToggle = (event: MouseEvent) => event.stopPropagation();

  const menuItems = [
    selectionMode
      ? { label: 'Done selecting', icon: Check, onSelect: exitSelection }
      : { label: 'Select streams', icon: ListChecks, onSelect: enterSelection },
    { label: 'New folder…', icon: FolderPlus, onSelect: () => setNewFolderOpen(true) },
  ];

  const renderRow = (stream: EventStream) => (
    <StreamRow
      key={stream.id}
      stream={stream}
      folders={folders}
      selected={selectionMode ? selectedIds.has(stream.id) : undefined}
      onToggleSelected={selectionMode ? toggleSelected : undefined}
      onOpen={() => onOpenStream(stream)}
    />
  );

  return (
    <div className="instance-row">
      <div
        className="instance-row-card"
        onClick={() => expand(!expanded)}
        role="button"
        tabIndex={0}
        aria-expanded={expanded}
        onKeyDown={(event) => {
          if (event.key === 'Enter' || event.key === ' ') {
            event.preventDefault();
            expand(!expanded);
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
          <IconButton icon={Plus} tooltip="New stream" size={20} iconSize={13} onClick={() => setNamingStream(true)} disabled={!instance} />
          <IconButton icon={Settings} tooltip="Instance settings" size={20} iconSize={13} onClick={handleOpenConfig} disabled={!instance} />
          <OverflowMenu label="Action" items={menuItems} />
        </div>
      </div>

      {selectionMode && expanded && (
        <div className="selection-bar" role="toolbar" aria-label="Stream selection">
          <span className="selection-bar-count">{selectedCount} selected</span>
          <span className="selection-bar-anchor">
            <button
              type="button"
              className="selection-bar-action"
              disabled={selectedCount === 0}
              onClick={() => {
                setBulkPickerError(null);
                setBulkPickerOpen((open) => !open);
              }}
            >
              <FolderInput size={13} />
              Move
            </button>
            {bulkPickerOpen && (
              <FolderPicker
                folders={folders}
                onCommit={(folder) => void handleBulkMove(folder)}
                onClose={() => {
                  setBulkPickerOpen(false);
                  setBulkPickerError(null);
                }}
                error={bulkPickerError}
              />
            )}
          </span>
          <button
            type="button"
            className="selection-bar-action"
            disabled={selectedCount === 0}
            onClick={() => setConfirmBulkArchive(true)}
          >
            <Archive size={13} />
            Archive
          </button>
          <button type="button" className="selection-bar-exit" onClick={exitSelection} aria-label="Exit selection">
            <X size={14} />
          </button>
        </div>
      )}

      {expanded && (
        <div className="instance-row-streams">
          <GroupedStreamList
            instanceId={promoted.instanceRef}
            registry={folders}
            streams={streams}
            renderRow={renderRow}
          />
        </div>
      )}

      <NewStreamModal
        open={namingStream}
        onClose={() => setNamingStream(false)}
        instanceId={instance?.id ?? ''}
        onCreated={handleStreamCreated}
      />
      <NewFolderModal
        open={newFolderOpen}
        onClose={() => setNewFolderOpen(false)}
        instanceId={promoted.instanceRef}
        folders={folders}
      />

      <Modal
        open={confirmBulkArchive}
        onClose={closeBulkArchive}
        title={`Archive ${selectedCount} ${selectedCount === 1 ? 'stream' : 'streams'}?`}
        buttons={
          bulkArchiveFailed !== null
            ? [{ label: 'Close', onClick: closeBulkArchive }]
            : [
                { label: 'Cancel', onClick: closeBulkArchive, disabled: bulkBusy },
                { label: 'Archive', tone: 'danger', onClick: () => void handleBulkArchive(), disabled: bulkBusy },
              ]
        }
      >
        {bulkArchiveFailed === null ? (
          <>
            <p className="modal-message">Their tapes are kept.</p>
            {selectedCount <= 5 && selectedCount > 0 && (
              <ul className="folder-modal-list">
                {selectedStreams.map((stream) => (
                  <li key={stream.id}>{stream.name}</li>
                ))}
              </ul>
            )}
          </>
        ) : (
          <div className="folder-modal-note">
            <p>These streams could not be archived:</p>
            <ul>
              {bulkArchiveFailed.map((name) => (
                <li key={name}>{name}</li>
              ))}
            </ul>
          </div>
        )}
      </Modal>
    </div>
  );
}
