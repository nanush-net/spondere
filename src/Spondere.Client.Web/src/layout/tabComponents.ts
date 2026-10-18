// Single source of truth for FlexLayout component names. Consumed by the
// layout model factories, the tab factory switches, the icon map, and the
// close guard. A component name not in this set is a compile error.
export const TabComponents = {
  // Outer viewport tabs.
  roster: 'roster',
  viewport: 'viewport',
  config: 'config',
  admin: 'admin',
  catalog: 'catalog',
  archetypeEditor: 'archetype-editor',
  // Inner pane tabs.
  chat: 'chat',
  liveGraph: 'live-graph',
  configOverrides: 'config-overrides',
  catalogInstances: 'catalog-instances',
  catalogArchetypes: 'catalog-archetypes',
  catalogPools: 'catalog-pools',
} as const;

export type TabComponent = (typeof TabComponents)[keyof typeof TabComponents];
