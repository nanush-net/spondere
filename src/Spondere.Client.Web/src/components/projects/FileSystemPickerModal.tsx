import { useEffect, useState } from 'react';
import { Modal } from '../ui/Modal';
import { useHubs } from '../../connection/HubContext';
import type { DirectoryListing } from '../../types/projects';

interface FileSystemPickerModalProps {
  open: boolean;
  onClose: () => void;
  title: string;
  // What the picker asks for. A folder is chosen with the Select button after
  // navigating; a file is chosen by clicking its row.
  mode?: 'folder' | 'file';
  // The subfolder checkbox's state on open. A new rule starts covering what is
  // under the path; picking a path for an existing rule starts from what that rule
  // already says, so browsing never changes a setting the user did not touch.
  initialIncludeSubfolders?: boolean;
  // The directory to open at. Empty or absent opens at the user's home directory,
  // which the client process resolves - the browser never guesses at a path.
  initialPath?: string;
  // Called with the chosen path and whether the choice covers subfolders.
  onSelect: (path: string, includeSubfolders: boolean) => void;
  // Multi-select for file mode only: file rows toggle instead of choosing, and
  // the footer's Attach button commits every selected file. Ignored in folder mode.
  multi?: boolean;
  // Called with every selected path, in selection order. Required when multi is set.
  onSelectMany?: (paths: string[]) => void;
}

// Browse this machine and pick a location.
//
// The listing comes from the client process, which owns the machine's filesystem;
// the browser never reads a directory itself. Name and kind only - a listing
// never returns file content. Folders and files are both selectable, because a
// binding or a rule may name either.
//
// The listing carries its own path and parent, so this surface never parses a
// separator or works out a root: the process that knows the platform is the one
// that answers.
export function FileSystemPickerModal({
  open,
  onClose,
  title,
  mode = 'folder',
  initialIncludeSubfolders = true,
  initialPath,
  onSelect,
  multi = false,
  onSelectMany,
}: FileSystemPickerModalProps) {
  const { filesystem } = useHubs();
  const [listing, setListing] = useState<DirectoryListing | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [includeSubfolders, setIncludeSubfolders] = useState(initialIncludeSubfolders);
  const [selected, setSelected] = useState<string[]>([]);
  const multiFile = mode === 'file' && multi;

  // Open where the caller asked, or at the user's home directory when it named no
  // start point. An empty path asks the client process for the home directory, so
  // the browser never guesses at a machine-specific path.
  useEffect(() => {
    if (!open) return;
    setError(null);
    setIncludeSubfolders(initialIncludeSubfolders);
    setSelected([]);
    void browse(initialPath ?? '');
    // The initial state is read when the modal opens, not on every render: a
    // caller that recomputes it must not reset a checkbox the user just changed.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [open]);

  const browse = async (nextPath: string) => {
    try {
      const next = await filesystem.invoke<DirectoryListing>('BrowseClientDirectory', nextPath);
      setListing(next);
      setError(null);
    } catch (failure) {
      // A directory that cannot be listed leaves the current one in place and
      // says why in the host's own words, rather than clearing the picker.
      setError(failure instanceof Error ? failure.message : 'The directory could not be listed.');
    }
  };

  const currentPath = listing?.path ?? '';

  const toggleSelected = (path: string) =>
    setSelected((current) =>
      current.includes(path) ? current.filter((entry) => entry !== path) : [...current, path],
    );

  let buttons;
  if (multiFile) {
    buttons = [
      { label: 'Cancel', onClick: onClose },
      {
        label: `Attach (${selected.length})`,
        tone: 'primary' as const,
        onClick: () => onSelectMany?.(selected),
        disabled: selected.length === 0,
      },
    ];
  } else if (mode === 'file') {
    buttons = [{ label: 'Cancel', onClick: onClose }];
  } else {
    buttons = [
      { label: 'Cancel', onClick: onClose },
      {
        label: 'Select',
        tone: 'primary' as const,
        onClick: () => {
          if (currentPath.length > 0) onSelect(currentPath, includeSubfolders);
        },
      },
    ];
  }

  return (
    <Modal
      open={open}
      onClose={onClose}
      title={title}
      wide
      buttons={buttons}
    >
      <div className="fs-picker">
        <div className="fs-picker-path">{currentPath.length > 0 ? currentPath : 'Home'}</div>

        {error !== null && <div className="fs-picker-error">{error}</div>}

        <div className="fs-picker-list">
          {listing?.parentPath != null && (
            <button className="fs-picker-row" onClick={() => void browse(listing.parentPath ?? '')}>
              ..
            </button>
          )}
          {(listing?.entries ?? []).map((entry) => {
            const selectable = multiFile && !entry.isDirectory;
            const isSelected = selectable && selected.includes(entry.fullPath);

            return (
              <button
                key={entry.fullPath}
                className={isSelected ? 'fs-picker-row fs-picker-row--selected' : 'fs-picker-row'}
                aria-pressed={selectable ? isSelected : undefined}
                onClick={() => {
                  if (entry.isDirectory) {
                    void browse(entry.fullPath);
                    return;
                  }
                  if (multiFile) {
                    toggleSelected(entry.fullPath);
                    return;
                  }
                  if (mode === 'file') onSelect(entry.fullPath, false);
                }}
              >
                {selectable && <span className="fs-picker-check">{isSelected ? '✓' : ''}</span>}
                {entry.name}
                {entry.isDirectory ? '/' : ''}
              </button>
            );
          })}
        </div>

        {mode === 'folder' && (
          <label className="fs-picker-subfolders">
            <input
              type="checkbox"
              checked={includeSubfolders}
              onChange={(event) => setIncludeSubfolders(event.target.checked)}
            />
            Include subfolders
          </label>
        )}
      </div>
    </Modal>
  );
}
