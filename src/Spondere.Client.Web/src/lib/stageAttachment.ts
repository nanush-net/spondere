import type { HubConnection } from "@microsoft/signalr";
import type { StagedAttachmentResult } from "../types/filesystem";

// Reads one file's bytes in the browser and stages them through the client
// process, which writes them to its temp directory and answers with the staged
// path. The browser never keeps the path for anything but sending; the staged
// file flows through the existing preview and send pipeline like any picked path.
export async function stageAttachment(
  filesystem: HubConnection,
  file: File,
): Promise<{ path: string } | { error: string }> {
  const base64 = await readAsBase64(file);
  const result = await filesystem.invoke<StagedAttachmentResult>(
    "StageAttachment",
    file.name,
    file.type,
    base64,
  );
  return result.path !== null ? { path: result.path } : { error: result.error ?? "The file could not be staged." };
}

// Base64 in chunks: a large file read as one string would blow the argument
// limit of String.fromCharCode.
function readAsBase64(file: File): Promise<string> {
  return file.arrayBuffer().then((buffer) => {
    const bytes = new Uint8Array(buffer);
    const chunkSize = 0x8000;
    let binary = "";
    for (let offset = 0; offset < bytes.length; offset += chunkSize) {
      binary += String.fromCharCode(...bytes.subarray(offset, offset + chunkSize));
    }
    return btoa(binary);
  });
}
