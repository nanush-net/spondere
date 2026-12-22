import { Actions, TabNode, type IJsonModel, type Model } from 'flexlayout-react';
import { TabComponents } from './tabComponents';
import { openTab } from './tabs';
import {
  CONFIG_OVERRIDES_PANE_ID,
  configOverridesPane,
  LIVE_GRAPH_PANE_ID,
  liveGraphPane,
  projectionPane,
  projectionPaneId,
} from './viewportModel';

// =========================================================================
// Outer layout persistence: reading a saved layout back into a model, and
// dropping tabs whose entity no longer exists.
// =========================================================================

// Parse a saved outer layout. The string is the FlexLayout model as it was
// serialized. Anything that does not parse into a model is a cache miss - the
// caller falls back to the factory layout.
export function fromJsonSafe(json: string): IJsonModel | null {
  let parsed: unknown;
  try {
    parsed = JSON.parse(json);
  } catch {
    return null;
  }

  if (typeof parsed !== 'object' || parsed === null) return null;

  const model = parsed as IJsonModel;
  if (typeof model.layout !== 'object' || model.layout === null) return null;

  return model;
}

// The entities a tab can name. A tab whose entity is missing cannot render.
export interface PruneSources {
  streamIds: ReadonlySet<string>;
  instanceIds: ReadonlySet<string>;
  archetypeIds: ReadonlySet<string>;
  projectIds: ReadonlySet<string>;
}

// Drop every tab whose stream, instance, or archetype no longer exists. Runs by
// action, never by rewriting the tree: FlexLayout removes a tabset emptied by a
// delete, so the arrangement of the surviving tabs is left alone.
//
// A catalog tab, the mcp and admin tabs, and the roster border tab name no
// entity, so they are never pruned.
export function pruneOuter(model: Model, sources: PruneSources): void {
  const doomed: string[] = [];

  model.visitNodes((node) => {
    if (!(node instanceof TabNode)) return;
    if (!isGone(node, sources)) return;
    doomed.push(node.getId());
  });

  for (const tabId of doomed) model.doAction(Actions.deleteTab(tabId));
}

// Make a viewport's panes match what the archetype declares now. Runs by action,
// so the arrangement of the panes that survive is left alone: a pane the
// archetype declares and the model lacks is added, and a pane the model holds
// that the archetype no longer declares is deleted. FlexLayout removes a tabset
// emptied by a delete.
//
// A declared pane is added to the active tabset, through the same helper the
// shell opens tabs with.
export function reconcilePanes(model: Model, streamId: string, projections: string[]): void {
  const declared = new Set<string>([
    ...projections.map(projectionPaneId),
    LIVE_GRAPH_PANE_ID,
    CONFIG_OVERRIDES_PANE_ID,
  ]);

  const present = new Set<string>();
  model.visitNodes((node) => {
    if (node instanceof TabNode) present.add(node.getId());
  });

  for (const projectionId of projections) {
    if (present.has(projectionPaneId(projectionId))) continue;
    openTab(model, projectionPane(projectionId));
  }

  // The panes every stream has, in the order the factory builds them.
  if (!present.has(LIVE_GRAPH_PANE_ID)) openTab(model, liveGraphPane());
  if (!present.has(CONFIG_OVERRIDES_PANE_ID)) openTab(model, configOverridesPane(streamId));

  const undeclared: string[] = [];
  model.visitNodes((node) => {
    if (!(node instanceof TabNode)) return;
    if (!declared.has(node.getId())) undeclared.push(node.getId());
  });

  for (const tabId of undeclared) model.doAction(Actions.deleteTab(tabId));
}

function isGone(tab: TabNode, sources: PruneSources): boolean {
  const config = tab.getConfig() ?? {};

  switch (tab.getComponent()) {
    case TabComponents.viewport:
      return typeof config.streamId === 'string' && !sources.streamIds.has(config.streamId);
    case TabComponents.config:
      return typeof config.instanceId === 'string' && !sources.instanceIds.has(config.instanceId);
    case TabComponents.archetypeEditor:
      return typeof config.archetypeId === 'string' && !sources.archetypeIds.has(config.archetypeId);
    case TabComponents.projectDetail:
      return typeof config.projectId === 'string' && !sources.projectIds.has(config.projectId);
    default:
      return false;
  }
}
