import { useQuery } from "@tanstack/react-query";
import { useHubs } from "../connection/HubContext";
import { queryKeys } from "./keys";
import type { FilePreviewResult } from "../types/filesystem";

// Previews a picked file the way the send path will read it: the preview is
// built from the same optimized bytes that would be stored and sent, so the
// thumbnail is what the model receives.
export function useFilePreview(path: string | null) {
  const { filesystem } = useHubs();

  return useQuery<FilePreviewResult | null>({
    queryKey: path ? queryKeys.filePreview(path) : ["filePreview", "none"],
    queryFn: async () => {
      if (!path) return null;
      return await filesystem.invoke<FilePreviewResult>("GetFilePreview", path);
    },
    enabled: path !== null,
  });
}
