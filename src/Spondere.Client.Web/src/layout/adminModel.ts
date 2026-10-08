import { Model, type IJsonModel } from 'flexlayout-react';

// =========================================================================
// Admin FlexLayout model: one per admin viewport, mirroring the stream
// viewport's inner model. Tabs are dockable/reorganizable by the user.
// "Local Models" is the first tab; more admin surfaces are added here.
// =========================================================================

export function createAdminModel(): Model {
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
              name: 'Local Models',
              component: 'admin-models',
            },
          ],
        },
      ],
    },
  };

  return Model.fromJson(json);
}
