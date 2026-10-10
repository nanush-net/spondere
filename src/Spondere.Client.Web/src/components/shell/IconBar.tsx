import { Users, LayoutGrid, ShieldUser } from 'lucide-react';
import { IconButton } from '../ui/IconButton';

interface IconBarProps {
  rosterVisible: boolean;
  onToggleRoster: () => void;
  onOpenCatalog: () => void;
  onOpenAdmin: () => void;
  avatarInitials: string;
}

// The left icon bar. Roster is a toggle whose state mirrors the roster border's
// visibility (it selects/deselects the roster tab); catalog and admin are plain
// actions that open their viewport. A workspace sibling will later share the
// roster's spot.
export function IconBar({ rosterVisible, onToggleRoster, onOpenCatalog, onOpenAdmin, avatarInitials }: IconBarProps) {
  return (
    <div className="icon-bar">
      <div className="icon-bar-nav">
        <IconButton icon={Users} tooltip="Roster" active={rosterVisible} size={32} iconSize={16} onClick={onToggleRoster} />
        <div className="icon-bar-separator" />
        <IconButton icon={LayoutGrid} tooltip="Catalog" size={32} iconSize={16} onClick={onOpenCatalog} />
        <IconButton icon={ShieldUser} tooltip="Admin" size={32} iconSize={16} onClick={onOpenAdmin} />
      </div>
      <div className="icon-bar-avatar">
        <span className="icon-bar-avatar-text">{avatarInitials}</span>
      </div>
    </div>
  );
}
