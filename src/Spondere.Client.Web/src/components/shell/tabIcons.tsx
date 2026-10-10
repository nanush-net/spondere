import {
  MessageSquare,
  LayoutGrid,
  SlidersHorizontal,
  Boxes,
  ShieldUser,
  Users,
  CassetteTape,
  Layers,
  Workflow,
} from "lucide-react";
import type { ComponentType } from "react";
import type { ITabRenderValues, TabNode } from "flexlayout-react";

// All FlexLayout component name strings. Used by tabIcons, layout model
// factories, and factory switches. A component name not in this union is
// a compile error.
export type TabComponent =
  | 'roster'
  | 'viewport'
  | 'config'
  | 'admin'
  | 'catalog'
  | 'archetype-editor'
  | 'chat'
  | 'live-canvas'
  | 'admin-models'
  | 'catalog-instances'
  | 'catalog-archetypes';

// Icon per FlexLayout tab component, keyed by component name. Used by both the
// outer layout (stream / instance config / admin viewport tabs) and the inner
// layouts (stream viewport panes, admin panes). A component with no entry
// renders without an icon.
export const TAB_ICONS: Partial<Record<TabComponent, ComponentType<{ size?: number }>>> = {
  // Outer viewport tabs.
  viewport: CassetteTape,
  config: SlidersHorizontal,
  admin: ShieldUser,
  catalog: LayoutGrid,
  roster: Users,
  "archetype-editor": Workflow,
  // Inner pane tabs.
  chat: MessageSquare,
  "live-canvas": LayoutGrid,
  "admin-models": Boxes,
  "catalog-instances": Layers,
  "catalog-archetypes": Workflow,
};

// Render the tab icon for a FlexLayout tab node. Called from onRenderTab
// in every Layout usage. No-op when the component has no icon.
export function renderTabIcon(node: TabNode, renderValues: ITabRenderValues): void {
  const Icon = TAB_ICONS[node.getComponent() as TabComponent];
  if (Icon) renderValues.leading = <Icon size={12} />;
}
