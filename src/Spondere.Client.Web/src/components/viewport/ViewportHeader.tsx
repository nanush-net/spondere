import type { MockViewport } from '../../mock/data';

interface ViewportHeaderProps {
  viewport: MockViewport;
}

export function ViewportHeader({ viewport }: ViewportHeaderProps) {
  return (
    <div className="viewport-header">
      <span className="viewport-header-title">{viewport.instanceName}</span>
      {viewport.context === 'stream' && (
        <>
          <span className="viewport-header-divider" />
          <span className="viewport-header-title">{viewport.streamName}</span>
        </>
      )}
    </div>
  );
}