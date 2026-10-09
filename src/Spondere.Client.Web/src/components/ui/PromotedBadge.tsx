import { Badge } from "./Badge";

// The "promoted" badge: marks an instance that is on the user's roster.
// Shared by the catalog instance row and the instance settings header. A thin
// domain wrapper over the shared Badge primitive.
export function PromotedBadge() {
  return (
    <Badge tone="primary" shape="pill">
      promoted
    </Badge>
  );
}
