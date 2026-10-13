import { Model, type IJsonModel } from 'flexlayout-react';
import { TabComponents } from './tabComponents';

// =========================================================================
// Outer FlexLayout model: roster (left border) + viewport tabsets (center)
// Starts empty - viewports are added dynamically when a stream is opened.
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
            component: TabComponents.roster,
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
          children: [],
        },
      ],
    },
  };

  return Model.fromJson(json);
}