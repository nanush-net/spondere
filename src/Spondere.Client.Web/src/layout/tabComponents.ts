// Single source of truth for FlexLayout component names. Consumed by the
// layout model factories, the tab factory switches, the icon map, and the
// close guard. A component name not in this set is a compile error.
export const TabComponents = {
  // Outer viewport tabs.
  roster: 'roster',
  projects: 'projects',
  viewport: 'viewport',
  config: 'config',
  admin: 'admin',
  user: 'user',
  mcp: 'mcp',
  archetypeEditor: 'archetype-editor',
  // One per project, opened from the projects pane.
  projectDetail: 'project-detail',
  // Catalog entity viewports. One per entity, each its own outer tab.
  catalogArchetypes: 'catalog-archetypes',
  catalogInstances: 'catalog-instances',
  catalogPools: 'catalog-pools',
  // Inner pane tabs.
  chat: 'chat',
  events: 'events',
  liveGraph: 'live-graph',
  configOverrides: 'config-overrides',
  // A projection the archetype declares that has no dedicated renderer yet.
  projection: 'projection',
} as const;

export type TabComponent = (typeof TabComponents)[keyof typeof TabComponents];

// Projection id -> the tab component that renders it. A projection missing from
// this map still gets its tab, rendered by the placeholder: the archetype asked
// for it, so hiding it would misreport what the stream runs.
const projectionComponentMap: Record<string, TabComponent> = {
  chat: TabComponents.chat,
  events: TabComponents.events,
};

// Projection id -> the tab component rendering it.
export function projectionComponent(projectionId: string): TabComponent {
  return projectionComponentMap[projectionId] ?? TabComponents.projection;
}
