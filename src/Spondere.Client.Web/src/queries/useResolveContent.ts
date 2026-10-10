import { useQuery } from "@tanstack/react-query";
import { useHubs } from "../connection/HubContext";
import { queryKeys } from "./keys";

// Resolves a content_ref to its text via StreamHub.ResolveContent.
// Content is immutable (content-addressed by SHA-256), so the cache never
// goes stale: once resolved, never refetch (the QueryClient default).
// Disabled when contentRef is null.
export function useResolveContent(contentRef: string | null) {
  const { stream } = useHubs();

  return useQuery<string | null>({
    queryKey: contentRef ? queryKeys.content(contentRef) : ["content", "none"],
    queryFn: async () => {
      if (!contentRef) return null;
      return await stream.invoke("ResolveContent", contentRef);
    },
    enabled: contentRef !== null,
  });
}
