import { Users, FolderTree, LayoutGrid, ShieldUser } from 'lucide-react';
import { Tooltip, TooltipTrigger, TooltipPortal, TooltipContent, TooltipArrow } from '@radix-ui/react-tooltip';
import type { ComponentType } from 'react';

interface IconBarProps {
  activePanel: string;
  onPanelChange: (panel: string) => void;
  onOpenCatalog: () => void;
  onOpenAdmin: () => void;
  avatarInitials: string;
}

interface NavItem {
  id: string;
  icon: ComponentType<{ size?: number }>;
  label: string;
  active: boolean;
}

export function IconBar({ activePanel, onPanelChange, onOpenCatalog, onOpenAdmin, avatarInitials }: IconBarProps) {
  const navItems: NavItem[] = [
    { id: 'roster', icon: Users, label: 'Roster', active: activePanel === 'roster' },
    { id: 'workspaces', icon: FolderTree, label: 'Workspaces', active: activePanel === 'workspaces' },
    { id: 'catalog', icon: LayoutGrid, label: 'Catalog', active: activePanel === 'catalog' },
    { id: 'admin', icon: ShieldUser, label: 'Admin', active: activePanel === 'admin' },
  ];

  return (
    <div className="icon-bar">
      <div className="icon-bar-nav">
        {navItems.map((item) => {
          const Icon = item.icon;
          return (
            <Tooltip key={item.id}>
              <TooltipTrigger asChild>
                <button
                  className={`icon-bar-button ${item.active ? 'icon-bar-button-active' : ''}`}
                  onClick={() => {
                    onPanelChange(item.id);
                    if (item.id === 'catalog') onOpenCatalog();
                    if (item.id === 'admin') onOpenAdmin();
                  }}
                >
                  <Icon size={16} />
                </button>
              </TooltipTrigger>
              <TooltipPortal>
                <TooltipContent className="spondere-tooltip-content" side="right" sideOffset={4}>
                  {item.label}
                  <TooltipArrow className="spondere-tooltip-arrow" />
                </TooltipContent>
              </TooltipPortal>
            </Tooltip>
          );
        })}
      </div>
      <div className="icon-bar-avatar">
        <span className="icon-bar-avatar-text">{avatarInitials}</span>
      </div>
    </div>
  );
}