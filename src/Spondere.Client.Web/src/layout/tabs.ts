import { Actions, DockLocation, type IJsonTabNode, type Model } from 'flexlayout-react';

// Find-or-create a FlexLayout tab. If the tab exists, select it. Otherwise add
// it to the active tabset (or the first tabset). No-op when no tabset exists.
//
// One owner for the move: the shell opens outer tabs through it, and pane
// reconcile adds a pane the archetype declares through it, so a tab is never
// added two different ways.
export function openTab(model: Model, tab: IJsonTabNode): void {
  const tabId = tab.id ?? '';
  if (tabId) {
    const existing = model.getNodeById(tabId);
    if (existing) {
      model.doAction(Actions.selectTab(tabId));
      return;
    }
  }

  const activeTabset = model.getActiveTabset();
  const tabsetId =
    activeTabset?.getId() ?? model.getRootRow()?.getChildren()[0]?.getId();
  if (!tabsetId) return;

  model.doAction(Actions.addTab(tab, tabsetId, DockLocation.CENTER, -1));
}
