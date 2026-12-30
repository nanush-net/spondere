// Hierarchical query keys. Structure enables scoped invalidation:
// invalidateQueries(['stream', streamId]) hits all sub-queries for that stream.
export const queryKeys = {
  roster: () => ["roster"] as const,
  streamStatuses: () => ["streamStatuses"] as const,
  // Pending gate holds, keyed by stream id. Fed by the gate hub's push handlers.
  gateHolds: () => ["gateHolds"] as const,
  runtimeStreams: () => ["runtimeStreams"] as const,
  // Streams whose runtime was built from an archetype that changed since. Fed
  // by the RunHub RuntimeStaleChanged push, seeded by GetStaleStreams.
  runtimeStaleStreams: () => ["runtimeStaleStreams"] as const,
  connection: () => ["connection"] as const,
  stream: (streamId: string) => ["stream", streamId] as const,
  // Projections are keyed per projection, not per stream: one stream runs
  // several, and each keeps its own state and its own derived timeline.
  projection: (streamId: string, projectionId: string) =>
    ["stream", streamId, "projection", projectionId] as const,
  projections: (streamId: string) => ["stream", streamId, "projection"] as const,
  timeline: (streamId: string, projectionId: string) =>
    ["stream", streamId, "timeline", projectionId] as const,
  // Keyed on the conditions, so a different filter is a different query.
  tapeSearch: (streamId: string, criteriaKey: string) =>
    ["stream", streamId, "tapeSearch", criteriaKey] as const,
  content: (ref: string) => ["content", ref] as const,
  // The control descriptors a stream's viewport renders, with the bound
  // trigger's kind resolved by the client process.
  streamControls: (streamId: string) => ["stream", streamId, "controls"] as const,
  // A preview of one picked file, keyed by its path.
  filePreview: (path: string) => ["filePreview", path] as const,
  configSurface: (archetypeId: string) =>
    ["configSurface", archetypeId] as const,
  // Pool reads. Every key sits under one root, so a pool write invalidates
  // every pool view with a single prefix invalidation.
  poolsRoot: () => ["pools"] as const,
  poolTypes: () => ["pools", "types"] as const,
  poolGroups: (typeName: string) => ["pools", "groups", typeName] as const,
  // Adapter keys come from the inference registry, not from a pool, so they sit
  // outside the pool root and are not invalidated by a pool write.
  adapterKeys: () => ["adapterKeys"] as const,
  // Credential presence per provider entry. Never the credential itself. Keyed
  // inside the entry's pool because a credential belongs to the host of that
  // pool's scope, and two scopes can hold an entry with the same id.
  providerSecret: (poolId: string, providerEntryId: string) =>
    ["providerSecret", poolId, providerEntryId] as const,
  archetype: (archetypeId: string) => ["archetype", archetypeId] as const,
  streamConfig: (streamId: string) => ["stream", streamId, "config"] as const,
  streamConfigIssues: (streamId: string) =>
    ["stream", streamId, "configIssues"] as const,
  instance: (instanceId: string) => ["instance", instanceId] as const,
  instanceProfileIssues: (instanceId: string) =>
    ["instance", instanceId, "profileIssues"] as const,
  instances: () => ["instances"] as const,
  archetypes: () => ["archetypes"] as const,
  projects: () => ["projects"] as const,
  project: (projectId: string) => ["projects", projectId] as const,
  // A project's filesystem rules, from the client's policy folder.
  pathRules: (projectId: string) => ["projects", projectId, "pathRules"] as const,
  instanceToolPolicy: (instanceId: string) => ["instances", instanceId, "toolPolicy"] as const,
  instanceDispatchPolicy: (instanceId: string) => ["instances", instanceId, "dispatchPolicy"] as const,
  streamToolPolicy: (streamId: string) => ["streams", streamId, "toolPolicy"] as const,
  crashDrafts: () => ["crashDrafts"] as const,
  nodeDescriptors: () => ["nodeDescriptors"] as const,
  registeredProjections: () => ["projections"] as const,
  mcpServers: () => ["mcpServers"] as const,
  mcpTools: (serverId: string) => ["mcp", serverId, "tools"] as const,
  mcpRunningServers: () => ["mcp", "running"] as const,
  mcpAuthStatus: (serverId: string) => ["mcp", serverId, "authStatus"] as const,
  // The caller's own identity (UserHub). One entry per client session.
  userProfile: () => ["user", "profile"] as const,
  // Admin surface (AdminHub). Sessions and pairing tokens are keyed under one
  // root each so a revocation invalidates the whole list in one call.
  adminUsers: () => ["admin", "users"] as const,
  // Unfiltered call is the root of the sessions subtree, so invalidating it
  // catches every per-user listing too.
  adminSessions: (userId?: string) =>
    userId ? (["admin", "sessions", userId] as const) : (["admin", "sessions"] as const),
  adminPairingTokens: () => ["admin", "pairingTokens"] as const,
  adminPairingAddresses: () => ["admin", "pairingAddresses"] as const,
};
