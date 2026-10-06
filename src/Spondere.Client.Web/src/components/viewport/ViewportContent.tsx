import { Layout } from 'flexlayout-react';
import { useMemo } from 'react';
import { createViewportModel } from '../../layout/viewportModel';
import type { EventStream, Promoted } from '../../types/wire';
import { ViewportHeader } from './ViewportHeader';
import { ChatView } from '../chat/ChatView';

interface ViewportContentProps {
  stream: EventStream;
  promoted: Promoted;
}

function PanePlaceholder({ label }: { label: string }) {
  return (
    <div className="pane-placeholder">
      <span className="pane-placeholder-label">{label}</span>
    </div>
  );
}

export function ViewportContent({ stream, promoted }: ViewportContentProps) {
  const model = useMemo(() => createViewportModel(), []);

  return (
    <div className="viewport-content">
      <ViewportHeader stream={stream} promoted={promoted} />
      <div className="viewport-flexlayout">
        <Layout
          model={model}
          factory={(node) => {
            const component = node.getComponent();
            if (component === 'chat') {
              return (
                <ChatView
                  streamId={stream.id}
                  instanceRef={stream.instanceRef}
                  assistantName={promoted.display.name}
                />
              );
            }
            if (component === 'live-canvas') return <PanePlaceholder label="graph" />;
            return <div>Unknown component: {component}</div>;
          }}
        />
      </div>
    </div>
  );
}