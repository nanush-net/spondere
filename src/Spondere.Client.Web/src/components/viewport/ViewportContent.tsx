import { Layout, type ITabRenderValues, type TabNode } from 'flexlayout-react';
import { useMemo } from 'react';
import { createViewportModel } from '../../layout/viewportModel';
import { TAB_ICONS } from '../shell/tabIcons';
import { useProjectionState } from '../../queries/useProjectionState';
import { useRoster } from '../../queries/useRoster';
import { useInstance } from '../../queries/useInstance';
import type { EventStream, Promoted } from '../../types/wire';
import { ViewportHeader } from './ViewportHeader';
import { ChatView } from '../chat/ChatView';
import { ConfigPage } from '../config/ConfigPage';
import { UnsavedDot } from '../ui/UnsavedDot';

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
          onRenderTab={(node: TabNode, renderValues: ITabRenderValues) => {
            const Icon = TAB_ICONS[node.getComponent() ?? ''];
            if (Icon) renderValues.leading = <Icon size={12} />;

            // Unsaved-changes indicator on the stream config pane tab (D-CS-053).
            if (node.getComponent() === 'config') {
              renderValues.buttons.push(
                <UnsavedDot key="unsaved" scopeKey={`stream:${stream.id}`} />,
              );
            }
          }}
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
            if (component === 'config') return <ConfigStreamPane streamId={stream.id} />;
            return <div>Unknown component: {component}</div>;
          }}
        />
      </div>
    </div>
  );
}

// Stream config pane: resolves the stream's instance (for archetypeRef) from
// the roster cache, then renders the shared ConfigPage in stream mode.
function ConfigStreamPane({ streamId }: { streamId: string }) {
  const { data: roster } = useRoster();
  const stream = roster?.streams.find((s) => s.id === streamId);
  const { data: instance } = useInstance(stream?.instanceRef ?? "");

  if (!stream || !instance) return <div className="pane-placeholder">Loading…</div>;

  return (
    <ConfigPage
      mode="stream"
      instanceId={instance.id}
      archetypeId={instance.archetypeRef}
      streamId={streamId}
      title={stream.name}
    />
  );
}
