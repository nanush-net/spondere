import { Badge, type BadgeShape } from "./Badge";

// The "promoted" badge: marks an instance that is on the user's roster.
// Shared by the catalog instance row and the instance settings header. A thin
// domain wrapper over the shared Badge primitive. `shape` and `className` are
// the caller's shape/sizing escapes (the catalog row shrinks it to a tag).
export function PromotedBadge({
  shape = "pill",
  className,
}: {
  shape?: BadgeShape;
  className?: string;
}) {
  return (
    <Badge tone="primary" shape={shape} tooltip="Show instance in roster" className={className}>
      Promoted
    </Badge>
  );
}
