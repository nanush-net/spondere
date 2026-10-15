// Hierarchical query keys. Structure enables scoped invalidation:
// invalidateQueries(['stream', streamId]) hits all sub-queries for that stream.
export const queryKeys = {
  roster: () => ["roster"] as const,
  streamStatuses: () => ["streamStatuses"] as const,
  connection: () => ["connection"] as const,
  stream: (streamId: string) => ["stream", streamId] as const,
  projection: (streamId: string) =>
    ["stream", streamId, "projection"] as const,
  timeline: (streamId: string) => ["stream", streamId, "timeline"] as const,
  content: (ref: string) => ["content", ref] as const,
  configSurface: (archetypeId: string) =>
    ["configSurface", archetypeId] as const,
  poolEntries: (poolName: string) => ["poolEntries", poolName] as const,
  archetype: (archetypeId: string) => ["archetype", archetypeId] as const,
  streamConfig: (streamId: string) => ["stream", streamId, "config"] as const,
  streamConfigIssues: (streamId: string) =>
    ["stream", streamId, "configIssues"] as const,
  instance: (instanceId: string) => ["instance", instanceId] as const,
  instanceProfileIssues: (instanceId: string) =>
    ["instance", instanceId, "profileIssues"] as const,
  instances: () => ["instances"] as const,
  archetypes: () => ["archetypes"] as const,
  crashDrafts: () => ["crashDrafts"] as const,
  nodeDescriptors: () => ["nodeDescriptors"] as const,
};