import type { EventStream, Promoted } from '../../types/wire';

interface ViewportHeaderProps {
  stream: EventStream;
  promoted: Promoted;
}

export function ViewportHeader({ stream, promoted }: ViewportHeaderProps) {
  return (
    <div className="viewport-header">
      <span className="viewport-header-title">{promoted.display.name}</span>
      <span className="viewport-header-divider" />
      <span className="viewport-header-title">{stream.name}</span>
    </div>
  );
}