import { Model, type IJsonModel } from 'flexlayout-react';
import { TabComponents } from './tabComponents';

// =========================================================================
// Inner FlexLayout model factory: one per viewport.
// Each viewport owns its own model - panes cannot cross viewport boundaries.
// =========================================================================

export function createViewportModel(streamId: string): Model {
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
              name: 'Chat',
              component: TabComponents.chat,
            },
            {
              type: 'tab',
              name: 'Live Graph',
              component: TabComponents.liveGraph,
            },
            {
              type: 'tab',
              name: 'Config Overrides',
              component: TabComponents.configOverrides,
              // The stream this config pane edits - read by the close guard to
              // resolve the tab's dirty state and save target.
              config: { streamId },
            },
          ],
        },
      ],
    },
  };

  return Model.fromJson(json);
}
