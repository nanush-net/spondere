import { useQuery } from "@tanstack/react-query";
import { useHubs } from "../connection/HubContext";
import { queryKeys } from "./keys";
import type { MediaType, ResolvedContent } from "../types/content";

// Resolves a content ref via StreamHub.ResolveContent. The caller supplies the
// media type from the content array it holds, because the content store keeps
// bytes only. Text parts come back as the text itself; binary parts as base64.
// Content is immutable (content-addressed by SHA-256), so the cache never goes
// stale: once resolved, never refetch (the QueryClient default). The key stays
// the ref alone. Disabled until both the ref and its media type are known.
export function useResolveContent(contentRef: string | null, mediaType: MediaType | null) {
  const { stream } = useHubs();

  return useQuery<ResolvedContent | null>({
    queryKey: contentRef ? queryKeys.content(contentRef) : ["content", "none"],
    queryFn: async () => {
      if (!contentRef || !mediaType) return null;
      return await stream.invoke<ResolvedContent>("ResolveContent", contentRef, mediaType);
    },
    enabled: contentRef !== null && mediaType !== null,
  });
}
