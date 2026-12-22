import { Users, ShieldUser, Folder, Plug } from 'lucide-react';
import { IconButton } from '../ui/IconButton';
import { CATALOG_ENTITIES, type CatalogEntity } from './catalogEntities';

// Tab ids of the MCP and admin viewports, matched against the selected tab for
// the active state. Mirrors the ids App opens the tabs with.
const MCP_TAB_ID = 'mcp';
const ADMIN_TAB_ID = 'admin';

interface IconBarProps {
  rosterVisible: boolean;
  onToggleRoster: () => void;
  projectsVisible: boolean;
  onToggleProjects: () => void;
  // The selected outer tab's id, or null when none is selected. Every
  // destination in the strip is an outer tab, so this one value drives all of
  // their active states - admin included.
  selectedTabId: string | null;
  onOpenCatalogEntity: (entity: CatalogEntity) => void;
  onOpenMcp: () => void;
  onOpenAdmin: () => void;
}

// The left icon bar. Every icon is a destination: roster toggles its border,
// the catalog entities, mcp, and admin open their viewport. Active state comes from
// the selected tab, so an icon lights up whether the user got there by icon,
// tab click, or a cross-pane jump. The catalog is not a destination of its own -
// it is the entity icons, so picking one is a single step.
export function IconBar({
  rosterVisible,
  onToggleRoster,
  projectsVisible,
  onToggleProjects,
  selectedTabId,
  onOpenCatalogEntity,
  onOpenMcp,
  onOpenAdmin,
}: IconBarProps) {
  return (
    <div className="icon-bar">
      <div className="icon-bar-nav">
        <IconButton
          icon={Users}
          tooltip="Roster"
          tooltipSide="right"
          active={rosterVisible}
          size={32}
          iconSize={16}
          onClick={onToggleRoster}
        />
        <IconButton
          icon={Folder}
          tooltip="Projects"
          tooltipSide="right"
          active={projectsVisible}
          size={32}
          iconSize={16}
          onClick={onToggleProjects}
        />
        <div className="icon-bar-separator" />
        {CATALOG_ENTITIES.map((entity) => (
          <IconButton
            key={entity.tabId}
            icon={entity.icon}
            tooltip={entity.label}
            tooltipSide="right"
            active={selectedTabId === entity.tabId}
            size={32}
            iconSize={16}
            onClick={() => onOpenCatalogEntity(entity)}
          />
        ))}
        <div className="icon-bar-separator" />
        <IconButton
          icon={Plug}
          tooltip="MCP"
          tooltipSide="right"
          active={selectedTabId === MCP_TAB_ID}
          size={32}
          iconSize={16}
          onClick={onOpenMcp}
        />
        <IconButton
          icon={ShieldUser}
          tooltip="Admin"
          tooltipSide="right"
          active={selectedTabId === ADMIN_TAB_ID}
          size={32}
          iconSize={16}
          onClick={onOpenAdmin}
        />
      </div>
    </div>
  );
}
