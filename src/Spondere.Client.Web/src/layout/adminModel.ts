import { Model, type IJsonModel } from 'flexlayout-react';

// =========================================================================
// Admin FlexLayout model: one per admin viewport, mirroring the stream
// viewport's inner model. The shell holds no admin surfaces yet - the tabset
// starts empty and dockable, ready for the first admin pane.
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
          children: [],
        },
      ],
    },
  };

  return Model.fromJson(json);
}
