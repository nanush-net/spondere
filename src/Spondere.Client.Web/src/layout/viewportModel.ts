import { Model, type IJsonModel, type IJsonTabNode } from 'flexlayout-react';
import { projectionComponent, TabComponents } from './tabComponents';

// =========================================================================
// Inner FlexLayout model factory: one per viewport.
// Each viewport owns its own model - panes cannot cross viewport boundaries.
// =========================================================================

// One pane per projection the archetype declares, plus the panes every stream
// has. A projection's pane carries its id, so the factory renders the component
// that projection maps to and the pane reads that projection's state. An
// archetype with no projection gets no projection pane - not an empty chat pane.
export function createViewportModel(streamId: string, projections: string[]): Model {
  const projectionTabs: IJsonTabNode[] = projections.map((projectionId) => ({
    type: 'tab',
    name: projectionTabName(projectionId),
    component: projectionComponent(projectionId),
    // The projection this pane renders - read by the factory.
    config: { projectionId },
  }));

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
            ...projectionTabs,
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

function projectionTabName(projectionId: string): string {
  return projectionId === 'chat' ? 'Chat' : projectionId;
}
