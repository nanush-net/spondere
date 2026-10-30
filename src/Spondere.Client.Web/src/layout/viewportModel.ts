import { Model, type IJsonModel, type IJsonTabNode } from 'flexlayout-react';
import { projectionComponent, TabComponents } from './tabComponents';

// =========================================================================
// Inner FlexLayout model factory: one per viewport.
// Each viewport owns its own model - panes cannot cross viewport boundaries.
// =========================================================================

// Pane ids. Stable, so a saved arrangement can be reconciled against the panes
// the archetype declares now. FlexLayout mints a fresh uuid for a tab opened
// without one, which no saved layout could ever match.
export function projectionPaneId(projectionId: string): string {
  return `projection-${projectionId}`;
}

export const LIVE_GRAPH_PANE_ID = 'live-graph';
export const CONFIG_OVERRIDES_PANE_ID = 'config-overrides';

// One pane per projection the archetype declares, plus the panes every stream
// has. A projection's pane carries its id, so the factory renders the component
// that projection maps to and the pane reads that projection's state. An
// archetype with no projection gets no projection pane - not an empty chat pane.
//
// A saved arrangement, when there is one, is used as the model; the panes the
// archetype declares are reconciled against it by the caller.
export function createViewportModel(
  streamId: string,
  projections: string[],
  saved?: IJsonModel,
): Model {
  if (saved) return Model.fromJson(saved);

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
            ...projections.map(projectionPane),
            liveGraphPane(),
            configOverridesPane(streamId),
          ],
        },
      ],
    },
  };

  return Model.fromJson(json);
}

// A projection's pane. The config names the projection, which the factory and
// the close guard read.
export function projectionPane(projectionId: string): IJsonTabNode {
  return {
    type: 'tab',
    id: projectionPaneId(projectionId),
    name: projectionTabName(projectionId),
    component: projectionComponent(projectionId),
    config: { projectionId },
  };
}

// The live graph pane. Every stream has one.
export function liveGraphPane(): IJsonTabNode {
  return {
    type: 'tab',
    id: LIVE_GRAPH_PANE_ID,
    name: 'Live Graph',
    component: TabComponents.liveGraph,
  };
}

// The config overrides pane. Every stream has one. The config names the stream,
// which the close guard reads to resolve the pane's dirty state and save target.
export function configOverridesPane(streamId: string): IJsonTabNode {
  return {
    type: 'tab',
    id: CONFIG_OVERRIDES_PANE_ID,
    name: 'Config Overrides',
    component: TabComponents.configOverrides,
    config: { streamId },
  };
}

function projectionTabName(projectionId: string): string {
  if (projectionId === 'chat') return 'Chat';
  if (projectionId === 'events') return 'Events';
  return projectionId;
}
