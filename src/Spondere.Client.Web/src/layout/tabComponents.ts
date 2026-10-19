// Single source of truth for FlexLayout component names. Consumed by the
// layout model factories, the tab factory switches, the icon map, and the
// close guard. A component name not in this set is a compile error.
export const TabComponents = {
  // Outer viewport tabs.
  roster: 'roster',
  viewport: 'viewport',
  config: 'config',
  admin: 'admin',
  archetypeEditor: 'archetype-editor',
  // Catalog entity viewports. One per entity, each its own outer tab.
  catalogArchetypes: 'catalog-archetypes',
  catalogInstances: 'catalog-instances',
  catalogPools: 'catalog-pools',
  // Inner pane tabs.
  chat: 'chat',
  liveGraph: 'live-graph',
  configOverrides: 'config-overrides',
} as const;

export type TabComponent = (typeof TabComponents)[keyof typeof TabComponents];
