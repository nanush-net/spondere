import { Model, type IJsonModel } from 'flexlayout-react';

// =========================================================================
// Outer FlexLayout model: roster (left border) + viewport tabsets (center)
// =========================================================================

export function createOuterModel(): Model {
  const json: IJsonModel = {
    global: {
      tabEnableClose: true,
      tabEnableDrag: true,
      tabSetEnableDrop: true,
      tabSetEnableDivide: true,
      tabSetEnableDeleteWhenEmpty: true,
      tabSetEnableMaximize: false,
    },
    borders: [
      {
        type: 'border',
        location: 'left',
        size: 298,
        minSize: 200,
        children: [
          {
            type: 'tab',
            name: 'Roster',
            component: 'roster',
            id: 'roster-tab',
            enableClose: false,
            enableDrag: false,
          },
        ],
      },
    ],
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
              name: 'Draft chapter 4',
              component: 'viewport',
              id: 'vp-1',
            },
            {
              type: 'tab',
              name: 'PR #142 review',
              component: 'viewport',
              id: 'vp-2',
            },
          ],
        },
      ],
    },
  };

  return Model.fromJson(json);
}