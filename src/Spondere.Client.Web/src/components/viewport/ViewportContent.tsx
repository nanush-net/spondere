import { Layout, type ITabRenderValues, type TabNode } from 'flexlayout-react';
import { useMemo } from 'react';
import { createViewportModel } from '../../layout/viewportModel';
import { renderTabIcon } from '../shell/tabIcons';
import { useProjectionState } from '../../queries/useProjectionState';
import { useRoster } from '../../queries/useRoster';
import { useInstance } from '../../queries/useInstance';
import type { EventStream, Promoted } from '../../types/wire';
import { readValueSlot } from '../../types/fieldAccess';
import { scopeKey } from '../../lib/scopeKey';
import { ViewportHeader } from './ViewportHeader';
import { TabComponents } from '../../layout/tabComponents';
import { ChatView } from '../chat/ChatView';
import { StreamConfigPage } from '../config/StreamConfigPage';
import { ConfigUnsavedDot } from '../ui/UnsavedDot';
import { LiveCanvasPane } from '../canvas/LiveCanvasPane';

interface ViewportContentProps {
  stream: EventStream;
  promoted: Promoted;
}

// Viewport content: the viewport-scoped owner of the projection subscription
// (D-UI-045 - subscribed when the stream viewport opens, unsubscribed when it
// closes). The header and the chat pane both read run status from the cache
// this subscription fills: the header directly, the chat pane via useRunStatus
// (the FlexLayout factory memoizes tab content, so props do not reach it).
export function ViewportContent({ stream, promoted }: ViewportContentProps) {
  const model = useMemo(() => createViewportModel(stream.id), [stream.id]);
  const { data: state } = useProjectionState(stream.id);
  const runStatus = state ? (readValueSlot(state, 'run_status') ?? null) : null;
  const { data: instance } = useInstance(stream.instanceRef ?? '');
  const assistantName = instance?.name ?? 'Assistant';

  return (
    <div className="viewport-content">
      <ViewportHeader stream={stream} promoted={promoted} runStatus={runStatus} />
      <div className="viewport-flexlayout">
        <Layout
          model={model}
          onRenderTab={(node: TabNode, renderValues: ITabRenderValues) => {
            renderTabIcon(node, renderValues);

            // Unsaved-changes indicator on the stream config pane tab (D-CS-053).
            if (node.getComponent() === TabComponents.configOverrides) {
              renderValues.buttons.push(
                <ConfigUnsavedDot key="unsaved" scopeKey={scopeKey('stream', stream.id)} />,
              );
            }
          }}
          factory={(node) => {
            const component = node.getComponent();
            if (component === TabComponents.chat) {
              return (
                <ChatView
                  streamId={stream.id}
                  instanceRef={stream.instanceRef}
                  assistantName={assistantName}
                />
              );
            }
            if (component === TabComponents.liveGraph) {
              return <LiveCanvasPane instanceRef={stream.instanceRef} />;
            }
            if (component === TabComponents.configOverrides) return <ConfigStreamPane streamId={stream.id} />;
            return <div>Unknown component: {component}</div>;
          }}
        />
      </div>
    </div>
  );
}

// Stream config pane: resolves the stream's instance (for archetypeRef) from
// the roster cache, then renders the stream config pane.
function ConfigStreamPane({ streamId }: { streamId: string }) {
  const { data: roster } = useRoster();
  const stream = roster?.streams.find((s) => s.id === streamId);
  const { data: instance } = useInstance(stream?.instanceRef ?? "");

  if (!stream || !instance) return <div className="pane-placeholder">Loading…</div>;

  return (
    <StreamConfigPage
      streamId={streamId}
      archetypeId={instance.archetypeRef}
      title={stream.name}
    />
  );
}
