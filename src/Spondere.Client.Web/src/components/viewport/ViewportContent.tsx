import { Layout } from 'flexlayout-react';
import { useMemo } from 'react';
import { createViewportModel } from '../../layout/viewportModel';
import type { MockViewport } from '../../mock/data';
import { ViewportHeader } from './ViewportHeader';

interface ViewportContentProps {
  viewport: MockViewport;
}

function PanePlaceholder({ label }: { label: string }) {
  return (
    <div className="pane-placeholder">
      <span className="pane-placeholder-label">{label}</span>
    </div>
  );
}

export function ViewportContent({ viewport }: ViewportContentProps) {
  const model = useMemo(() => createViewportModel(), []);

  return (
    <div className="viewport-content">
      <ViewportHeader viewport={viewport} />
      <div className="viewport-flexlayout">
        <Layout
          model={model}
          factory={(node) => {
            const component = node.getComponent();
            if (component === 'chat') return <PanePlaceholder label="chat" />;
            if (component === 'live-canvas') return <PanePlaceholder label="graph" />;
            return <div>Unknown component: {component}</div>;
          }}
        />
      </div>
    </div>
  );
}