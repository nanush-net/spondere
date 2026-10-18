import { Model, type IJsonModel } from 'flexlayout-react';
import { TabComponents } from './tabComponents';

// =========================================================================
// Catalog FlexLayout model: one per catalog viewport, mirroring the admin
// viewport's inner model. Three tabs - Instances (all instances, promoted or
// not), Archetypes (all archetypes), and Pools (every pool by type). Tabs are
// dockable/reorganizable.
// =========================================================================

export function createCatalogModel(): Model {
  const json: IJsonModel = {
    global: {
      tabEnableClose: false,
      tabEnableDrag: true,
      tabSetEnableDrop: true,
      tabSetEnableDivide: true,
      tabSetEnableDeleteWhenEmpty: true,
      tabSetEnableMaximize: false,
    },
    borders: [],
    layout: {
      type: 'row',
      weight: 100,
      children: [
        {
          type: 'tabset',
          weight: 100,
          children: [
            {
              type: 'tab',
              name: 'Instances',
              component: TabComponents.catalogInstances,
              id: 'catalog-instances',
            },
            {
              type: 'tab',
              name: 'Archetypes',
              component: TabComponents.catalogArchetypes,
              id: 'catalog-archetypes',
            },
            {
              type: 'tab',
              name: 'Pools',
              component: TabComponents.catalogPools,
              id: 'catalog-pools',
            },
          ],
        },
      ],
    },
  };

  return Model.fromJson(json);
}
