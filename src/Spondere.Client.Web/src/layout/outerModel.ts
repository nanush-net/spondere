import {
  Model,
  type IJsonBorderNode,
  type IJsonModel,
  type IJsonTabGroupNode,
  type IJsonTabNode,
} from 'flexlayout-react';
import { TabComponents } from './tabComponents';

// =========================================================================
// Outer FlexLayout model: roster (left border) + viewport tabsets (center)
// The factory center holds the Instances tab; viewports are added dynamically
// when a stream is opened.
// =========================================================================

// The factory's model: the global flags the shell is built against, the roster
// border, and a tabset holding the Instances catalog - the surface a fresh
// sign-in has nothing else to open, and the shared templates the admin seeded
// land in.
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
          {
            type: 'tab',
            name: 'Projects',
            component: TabComponents.projects,
            id: 'projects-tab',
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
              name: 'Instances',
              component: TabComponents.catalogInstances,
              id: TabComponents.catalogInstances,
            },
          ],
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
// rather than refusing to start. A saved layout whose center holds no tabs is
// the same case: closing every tab is an empty desk, and the factory tab opens
// instead of a blank one. The saved borders are still restored, so the sidebar
// keeps its size and selection.
export function createOuterModel(saved?: IJsonModel): Model {
  const factory = factoryJson();

  if (!saved) return Model.fromJson(factory);

  try {
    return Model.fromJson({
      ...factory,
      borders: mergeBorders(factory, saved),
      layout: hasCenterTab(saved.layout) ? saved.layout : factory.layout,
    });
  } catch {
    return Model.fromJson(factory);
  }
}

// Whether the saved center layout holds any tab. The borders always hold the
// roster and the projects tab, so they are not what "empty" means.
function hasCenterTab(node: unknown): boolean {
  if (typeof node !== 'object' || node === null) return false;
  if (Array.isArray(node)) return node.some(hasCenterTab);

  const record = node as Record<string, unknown>;
  if (record.type === 'tab') return true;

  return Object.values(record).some(hasCenterTab);
}

// The borders to restore: the saved ones, with any factory tab they do not name
// appended.
//
// A sidebar tab is a destination in the icon strip, and the strip opens it by
// selecting a tab id. A tab the model does not hold cannot be selected, so an
// icon added after a layout was saved would do nothing at all. The saved border
// keeps its order, its size, and its selected tab; the build's newer tabs are
// added to it. Tabs the saved layout already names are left exactly as saved.
function mergeBorders(factory: IJsonModel, saved: IJsonModel): IJsonBorderNode[] {
  const factoryBorders = factory.borders ?? [];
  const savedBorders = saved.borders ?? [];

  if (savedBorders.length === 0) return factoryBorders;

  const merged = savedBorders.map((savedBorder) => {
    const factoryBorder = factoryBorders.find(
      (candidate) => candidate.location === savedBorder.location,
    );

    return factoryBorder ? mergeBorderTabs(factoryBorder, savedBorder) : savedBorder;
  });

  // A border the build added since the layout was saved has no saved counterpart
  // to merge into, so it is taken whole.
  for (const factoryBorder of factoryBorders) {
    const present = merged.some((border) => border.location === factoryBorder.location);
    if (!present) merged.push(factoryBorder);
  }

  return merged;
}

// One border: the saved tabs in their saved order, then every factory tab the
// saved border does not already hold.
function mergeBorderTabs(
  factoryBorder: IJsonBorderNode,
  savedBorder: IJsonBorderNode,
): IJsonBorderNode {
  const savedTabs = savedBorder.children ?? [];
  const savedIds = new Set(savedTabs.map(tabIdOf).filter(isTabId));

  const added = (factoryBorder.children ?? []).filter((child) => {
    const id = tabIdOf(child);
    return id !== null && !savedIds.has(id);
  });

  return { ...savedBorder, children: [...savedTabs, ...added] };
}

// A border holds tabs and, in a layout that groups them, tab groups. Only a tab
// carries the id a sidebar icon selects by, so a group is skipped when the merge
// collects the ids already present.
type BorderChild = IJsonTabNode | IJsonTabGroupNode;

function tabIdOf(child: BorderChild): string | null {
  if (child.type === 'tabgroup') return null;
  return child.id ?? null;
}

function isTabId(id: string | null): id is string {
  return id !== null;
}
