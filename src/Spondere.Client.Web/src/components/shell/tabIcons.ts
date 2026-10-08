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

// Icon per FlexLayout tab component, keyed by component name. Used by both the
// outer layout (stream / instance config / admin viewport tabs) and the inner
// layouts (stream viewport panes, admin panes). A component with no entry
// renders without an icon.
export const TAB_ICONS: Record<string, ComponentType<{ size?: number }>> = {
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
