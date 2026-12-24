import { Badge } from './Badge';

// The badge marking a shared (public) entity in the catalog. Shows whose it
// is when the server stamped a display name.
export function SharedBadge({ ownerName }: { ownerName?: string | null }) {
  return (
    <Badge tone="info" shape="tag" tooltip={ownerName ? `Shared by ${ownerName}` : 'Shared with everyone'}>
      Shared
    </Badge>
  );
}
