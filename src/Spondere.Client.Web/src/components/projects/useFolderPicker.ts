import { useCallback, useRef, useState } from 'react';
import { useHubs } from '../../connection/HubContext';
import type { PathPickResult } from '../../types/projects';

// A folder the user chose, and whether the choice covers what is under it.
export interface FolderChoice {
  path: string;
  includeSubfolders: boolean;
}

export interface FolderPickRequest {
  // What kind of location to ask for. Defaults to 'folder'.
  kind?: 'folder' | 'file';
  // The dialog's caption.
  title: string;
  // The folder to open at. Omit to let the platform choose.
  startPath?: string;
  // What the in-browser fallback should offer for subfolders. The native dialog
  // asks only for a location, so a native answer keeps this value. File mode
  // ignores this and always reports false.
  includeSubfolders?: boolean;
}

export interface FolderPicker {
  // Resolves to the chosen location, or null when nothing was chosen.
  pick: (request: FolderPickRequest) => Promise<FolderChoice | null>;
  // Resolves to every chosen file, or null when nothing was chosen. File picks only.
  pickMany: (request: PickManyRequest) => Promise<string[] | null>;
  // Whether the in-browser picker is currently answering on the caller's behalf.
  fallbackOpen: boolean;
  // The folder the in-browser picker should open at.
  fallbackStartPath: string | undefined;
  // The in-browser picker's starting answer for subfolders.
  fallbackIncludeSubfolders: boolean;
  // What kind of location the in-browser picker is asking for.
  fallbackKind: 'folder' | 'file';
  // Reports the in-browser picker's choice.
  resolveFallback: (path: string, includeSubfolders: boolean) => void;
  // Reports the in-browser picker's multi-file choice.
  resolveFallbackMany: (paths: string[]) => void;
  // Dismisses the in-browser picker without a choice.
  closeFallback: () => void;
}

export interface PickManyRequest {
  // The dialog's caption.
  title: string;
  // The folder to open at. Omit to let the platform choose.
  startPath?: string;
}

// Asks for a location: the machine's own dialog first, the in-browser picker when
// that dialog cannot open.
//
// The native dialog is the only thing that produces an absolute path the gate can
// canonicalize and enforce, so it is asked first. It cannot always answer - a
// headless client, a browser on another machine, a desktop with no dialog tool -
// and in those cases the client reports "Unavailable" rather than failing. The
// caller then gets FileSystemPickerModal, which is drawn in the browser and so is
// always on the screen the user is looking at.
//
// Both halves live here because three surfaces ask the same question, and a caller
// that had to remember the fallback would eventually forget it. The two answers
// differ in one honest way: the native dialog asks only for a location, so its
// answer carries the subfolder setting the caller proposed, while the in-browser
// picker asks about subfolders itself and its answer carries what the user chose.
export function useFolderPicker(): FolderPicker {
  const { filesystem } = useHubs();
  const [fallbackOpen, setFallbackOpen] = useState(false);
  const [fallbackStartPath, setFallbackStartPath] = useState<string | undefined>(undefined);
  const [fallbackIncludeSubfolders, setFallbackIncludeSubfolders] = useState(true);
  const [fallbackKind, setFallbackKind] = useState<'folder' | 'file'>('folder');

  // The waiting caller's resolver. A ref, not state: it must not trigger a render,
  // and it is written and read inside one call.
  const pendingRef = useRef<((choice: FolderChoice | null) => void) | null>(null);
  const pendingManyRef = useRef<((paths: string[] | null) => void) | null>(null);

  const pick = useCallback(
    async (request: FolderPickRequest): Promise<FolderChoice | null> => {
      const kind = request.kind ?? 'folder';
      const includeSubfolders = kind === 'file' ? false : (request.includeSubfolders ?? true);

      // PickClientFile takes an explicit allowMultiple flag - SignalR binds positionally
      // and does not apply a C# default value for an omitted argument.
      const startPath = request.startPath ?? '';
      const result = kind === 'file'
        ? await filesystem.invoke<PathPickResult>('PickClientFile', request.title, startPath, false)
        : await filesystem.invoke<PathPickResult>('PickClientFolder', request.title, startPath);

      if (result.status === 'Picked' && result.paths.length > 0) {
        return { path: result.paths[0], includeSubfolders };
      }

      // A dismissed dialog and a dialog already open both end the request: there
      // is nothing to fall back from, and nothing was chosen.
      if (result.status === 'Cancelled' || result.status === 'Busy') return null;

      // Unavailable or Failed: this machine cannot present its own dialog, so the
      // in-browser picker answers instead. The promise is parked until it does.
      return await new Promise<FolderChoice | null>((resolve) => {
        pendingRef.current = resolve;
        setFallbackStartPath(request.startPath);
        setFallbackIncludeSubfolders(includeSubfolders);
        setFallbackKind(kind);
        setFallbackOpen(true);
      });
    },
    [filesystem],
  );

  const pickMany = useCallback(
    async (request: PickManyRequest): Promise<string[] | null> => {
      const result = await filesystem.invoke<PathPickResult>(
        'PickClientFile',
        request.title,
        request.startPath ?? '',
        true,
      );

      if (result.status === 'Picked') return result.paths;

      // A dismissed dialog and a dialog already open both end the request: there
      // is nothing to fall back from, and nothing was chosen.
      if (result.status === 'Cancelled' || result.status === 'Busy') return null;

      // Unavailable or Failed: this machine cannot present its own dialog, so the
      // in-browser picker answers instead. The promise is parked until it does.
      return await new Promise<string[] | null>((resolve) => {
        pendingManyRef.current = resolve;
        setFallbackStartPath(request.startPath);
        setFallbackIncludeSubfolders(false);
        setFallbackKind('file');
        setFallbackOpen(true);
      });
    },
    [filesystem],
  );

  const settle = (choice: FolderChoice | null) => {
    setFallbackOpen(false);
    pendingRef.current?.(choice);
    pendingRef.current = null;
  };

  const settleMany = (paths: string[] | null) => {
    setFallbackOpen(false);
    pendingManyRef.current?.(paths);
    pendingManyRef.current = null;
  };

  return {
    pick,
    pickMany,
    fallbackOpen,
    fallbackStartPath,
    fallbackIncludeSubfolders,
    fallbackKind,
    resolveFallback: (path, includeSubfolders) => settle({ path, includeSubfolders }),
    resolveFallbackMany: (paths) => settleMany(paths),
    closeFallback: () => {
      settle(null);
      settleMany(null);
    },
  };
}
