import { Boxes, Layers, Workflow } from 'lucide-react';
import type { ComponentType } from 'react';
import { TabComponents, type TabComponent } from '../../layout/tabComponents';

// The catalog entities. Each is one destination in the left icon strip and one
// outer viewport tab: the strip picks the surface, the viewport owns its own
// list and detail. A new entity (triggers, projections) is an entry here plus
// its pane component - the strip, the tabs, and the active state follow.
export interface CatalogEntity {
  // The FlexLayout tab id. Stable across opens so a second click selects the
  // existing tab instead of adding another.
  tabId: string;
  label: string;
  icon: ComponentType<{ size?: number }>;
  component: TabComponent;
}

// Ordered by what an entity is: an archetype defines, an instance runs, a pool
// feeds both.
export const CATALOG_ENTITIES: CatalogEntity[] = [
  {
    tabId: 'catalog-archetypes',
    label: 'Archetypes',
    icon: Workflow,
    component: TabComponents.catalogArchetypes,
  },
  {
    tabId: 'catalog-instances',
    label: 'Instances',
    icon: Layers,
    component: TabComponents.catalogInstances,
  },
  {
    tabId: 'catalog-pools',
    label: 'Pools',
    icon: Boxes,
    component: TabComponents.catalogPools,
  },
];
