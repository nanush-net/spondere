import { Layout } from 'flexlayout-react';
import { useMemo } from 'react';
import { createViewportModel } from '../../layout/viewportModel';
import { useProjectionState } from '../../queries/useProjectionState';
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

// Viewport content: the viewport-scoped owner of the projection subscription
// (D-UI-045 - subscribed when the stream viewport opens, unsubscribed when it
// closes). The header and the chat pane both read run status from the cache
// this subscription fills: the header directly, the chat pane via useRunStatus
// (the FlexLayout factory memoizes tab content, so props do not reach it).
export function ViewportContent({ stream, promoted }: ViewportContentProps) {
  const model = useMemo(() => createViewportModel(), []);
  const { data: state } = useProjectionState(stream.id);
  const runStatus = (state?.valueSlots['run_status'] as string | null) ?? null;

  return (
    <div className="viewport-content">
      <ViewportHeader stream={stream} promoted={promoted} runStatus={runStatus} />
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
