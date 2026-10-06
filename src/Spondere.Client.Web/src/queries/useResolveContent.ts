import { useQuery } from "@tanstack/react-query";
import { useHubs } from "../connection/HubContext";
import { queryKeys } from "./keys";

// Resolves a content_ref to its text via StreamHub.ResolveContent.
// Content is immutable (content-addressed by SHA-256), so staleTime is
// Infinity: once resolved, never refetch. Disabled when contentRef is null.
export function useResolveContent(contentRef: string | null) {
  const { stream } = useHubs();

  return useQuery<string | null>({
    queryKey: contentRef ? queryKeys.content(contentRef) : ["content", "none"],
    queryFn: async () => {
      if (!contentRef) return null;
      return await stream.invoke("ResolveContent", contentRef);
    },
    enabled: contentRef !== null,
    staleTime: Infinity,
    refetchOnWindowFocus: false,
  });
}
