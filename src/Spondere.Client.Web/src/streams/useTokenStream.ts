import { useEffect, useState } from "react";
import { useHubs } from "../connection/HubContext";

// Consumes SignalR streaming (connection.stream("StreamTokens", streamId)).
// Yields tokens into component-local state. Clears buffer on
// ProjectionStateChanged (message complete). Step 3: transport proof only.
export function useTokenStream(streamId: string | null): {
  tokens: string[];
  isStreaming: boolean;
} {
  const { stream } = useHubs();
  const [tokens, setTokens] = useState<string[]>([]);
  const [isStreaming, setIsStreaming] = useState(false);

  useEffect(() => {
    if (!streamId) return;

    // placeholder - step 5 wires actual token streaming.
    // Step 3: transport proof - the hub returns an empty IAsyncEnumerable
    // that completes immediately. This proves the streaming channel works.
    setIsStreaming(true);

    const subscription = stream.stream("StreamTokens", streamId);

    subscription.subscribe({
      next: (token: string) => {
        setTokens((prev) => [...prev, token]);
      },
      complete: () => {
        setIsStreaming(false);
      },
      error: () => {
        setIsStreaming(false);
      },
    });

    return () => {
      setTokens([]);
      setIsStreaming(false);
    };
  }, [stream, streamId]);

  return { tokens, isStreaming };
}