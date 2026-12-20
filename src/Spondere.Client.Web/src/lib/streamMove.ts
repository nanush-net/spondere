export interface MoveResult {
  // Streams whose move failed; they keep their previous folder.
  failed: string[];
}

// Moves streams to a folder, creating the folder in the instance's registry
// first when it does not exist yet (the "Create '<name>'" affordance commits a
// folder that is not in the registry yet). folder === null unfiles.
//
// Per-stream failure is isolated: a stream that fails to move does not stop
// the rest, so the caller can report exactly which ones are left.
export async function moveStreamsToFolder(
  registry: string[],
  streamIds: string[],
  folder: string | null,
  createFolder: (name: string) => Promise<unknown>,
  setStreamFolder: (streamId: string, folder: string | null) => Promise<unknown>,
): Promise<MoveResult> {
  if (
    folder !== null &&
    !registry.some((entry) => entry.toLowerCase() === folder.toLowerCase())
  ) {
    await createFolder(folder);
  }

  const failed: string[] = [];
  for (const id of streamIds) {
    try {
      await setStreamFolder(id, folder);
    } catch {
      failed.push(id);
    }
  }
  return { failed };
}
