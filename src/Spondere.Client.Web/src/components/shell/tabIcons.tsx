import {
  MessageSquare,
  LayoutGrid,
  SlidersHorizontal,
  Boxes,
  ShieldUser,
  Users,
  CassetteTape,
  Layers,
  ListTree,
  Workflow,
  FolderKanban,
  Plug,
} from "lucide-react";
import type { ComponentType } from "react";
import type { ITabRenderValues, TabNode } from "flexlayout-react";
import { TabComponents, type TabComponent } from "../../layout/tabComponents";

// Icon per FlexLayout tab component, keyed by component name. Used by both the
// outer layout (stream / instance config / admin / catalog entity tabs) and the
// inner layouts (stream viewport panes, admin panes). A component with no entry
// renders without an icon.
export const TAB_ICONS: Partial<Record<TabComponent, ComponentType<{ size?: number }>>> = {
  // Outer viewport tabs.
  [TabComponents.viewport]: CassetteTape,
  [TabComponents.config]: SlidersHorizontal,
  [TabComponents.admin]: ShieldUser,
  [TabComponents.roster]: Users,
  [TabComponents.projects]: FolderKanban,
  [TabComponents.projectDetail]: FolderKanban,
  [TabComponents.archetypeEditor]: Workflow,
  [TabComponents.catalogArchetypes]: Workflow,
  [TabComponents.catalogInstances]: Layers,
  [TabComponents.catalogPools]: Boxes,
  // Inner pane tabs.
  [TabComponents.mcp]: Plug,
  [TabComponents.chat]: MessageSquare,
  [TabComponents.events]: ListTree,
  [TabComponents.liveGraph]: LayoutGrid,
  [TabComponents.configOverrides]: SlidersHorizontal,
};

// Render the tab icon for a FlexLayout tab node. Called from onRenderTab
// in every Layout usage. No-op when the component has no icon.
export function renderTabIcon(node: TabNode, renderValues: ITabRenderValues): void {
  const Icon = TAB_ICONS[node.getComponent() as TabComponent];
  if (Icon) renderValues.leading = <Icon size={12} />;
}
