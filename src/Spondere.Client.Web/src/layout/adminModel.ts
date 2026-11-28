import { Model, type IJsonModel } from 'flexlayout-react';
import { TabComponents } from './tabComponents';

// =========================================================================
// Admin FlexLayout model: one per admin viewport, mirroring the stream
// viewport's inner model. Opens with the MCP servers pane; further admin
// panes dock alongside it.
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
              id: 'mcp',
              name: 'MCP Servers',
              component: TabComponents.mcp,
            },
          ],
        },
      ],
    },
  };

  return Model.fromJson(json);
}
