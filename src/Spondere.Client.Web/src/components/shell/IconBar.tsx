import { Users, Folder } from 'lucide-react';
import { IconButton } from '../ui/IconButton';
import { CATALOG_ENTITIES, type CatalogEntity } from './catalogEntities';
import { ADMIN_TAB_ICON, MCP_TAB_ICON, USER_TAB_ICON } from './tabIcons';
import { TabComponents } from '../../layout/tabComponents';
import { useAuthStore } from '../../store/authStore';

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
  onOpenUser: () => void;
  onOpenAdmin: () => void;
}

// The left icon bar. Every icon is a destination: roster toggles its border,
// the catalog entities open their catalog viewports, and mcp, user, and admin
// open their viewports. Active state comes from the selected tab, so an icon
// lights up whether the user got there by icon, tab click, or a cross-pane
// jump. The catalog is not a destination of its own - it is the entity icons,
// so picking one is a single step.
// The admin icon is rendered for the admin role only. This is a cosmetic
// gate - the server enforces the role on every admin route regardless.
export function IconBar({
  rosterVisible,
  onToggleRoster,
  projectsVisible,
  onToggleProjects,
  selectedTabId,
  onOpenCatalogEntity,
  onOpenMcp,
  onOpenUser,
  onOpenAdmin,
}: IconBarProps) {
  const role = useAuthStore((s) => s.role);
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
          icon={MCP_TAB_ICON}
          tooltip="MCP"
          tooltipSide="right"
          active={selectedTabId === TabComponents.mcp}
          size={32}
          iconSize={16}
          onClick={onOpenMcp}
        />
        <IconButton
          icon={USER_TAB_ICON}
          tooltip="User"
          tooltipSide="right"
          active={selectedTabId === TabComponents.user}
          size={32}
          iconSize={16}
          onClick={onOpenUser}
        />
        {role === 'admin' && (
          <IconButton
            icon={ADMIN_TAB_ICON}
            tooltip="Admin"
            tooltipSide="right"
            active={selectedTabId === TabComponents.admin}
            size={32}
            iconSize={16}
            onClick={onOpenAdmin}
          />
        )}
      </div>
    </div>
  );
}
