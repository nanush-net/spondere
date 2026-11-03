import type { QueryClient } from "@tanstack/react-query";
import { queryKeys } from "./keys";
import type { RosterDto } from "../types/entities";

// Invalidate the stream-scoped config queries for every stream of an instance.
// A stream's effective profile is derived from the instance's base profile, so
// when the instance profile changes the open stream config panes and their
// validity warnings must refetch - otherwise a pane goes stale until the stream
// is reopened. The stream list comes from the roster cache; a missing roster
// means nothing is open to refresh.
export function invalidateInstanceStreamConfigs(
  queryClient: QueryClient,
  instanceId: string,
): void {
  const roster = queryClient.getQueryData<RosterDto>(queryKeys.roster());
  if (!roster) return;

  for (const stream of roster.streams) {
    if (stream.instanceRef !== instanceId) continue;
    queryClient.invalidateQueries({ queryKey: queryKeys.streamConfig(stream.id) });
    queryClient.invalidateQueries({ queryKey: queryKeys.streamConfigIssues(stream.id) });
  }
}
