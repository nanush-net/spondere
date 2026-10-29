import { Model, type IJsonModel } from 'flexlayout-react';
import { TabComponents } from './tabComponents';

// =========================================================================
// Outer FlexLayout model: roster (left border) + viewport tabsets (center)
// Starts empty - viewports are added dynamically when a stream is opened.
// =========================================================================

// The factory's model: the global flags the shell is built against, the roster
// border, and one empty tabset for viewports.
function factoryJson(): IJsonModel {
  return {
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
}

// Build the outer model, restoring a saved layout when there is one. Only the
// saved borders and layout are taken: the global block stays the factory's, so a
// later change to a global flag is not overridden by every layout saved before it.
//
// A saved layout this build cannot build is a cache miss, not a failure. The
// editor is a surface, not a data store, so it opens on the factory layout
// rather than refusing to start.
export function createOuterModel(saved?: IJsonModel): Model {
  const factory = factoryJson();

  if (!saved) return Model.fromJson(factory);

  try {
    return Model.fromJson({
      ...factory,
      borders: saved.borders ?? factory.borders,
      layout: saved.layout,
    });
  } catch {
    return Model.fromJson(factory);
  }
}
