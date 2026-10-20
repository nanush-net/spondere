import { Layout, type ITabRenderValues, type TabNode } from 'flexlayout-react';
import { useMemo } from 'react';
import { createViewportModel } from '../../layout/viewportModel';
import { renderTabIcon } from '../shell/tabIcons';
import { useProjectionState } from '../../queries/useProjectionState';
import { useRunStatus } from '../../queries/useRunStatus';
import { useRoster } from '../../queries/useRoster';
import { useInstance } from '../../queries/useInstance';
import { useArchetype } from '../../queries/useArchetype';
import type { EventStream, Promoted } from '../../types/wire';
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

// The projection whose run status the header shows. A stream runs one projection
// per id and the chat projection is the one that carries a run, so its status is
// the stream's status. A stream without it shows none.
const STATUS_PROJECTION_ID = 'chat';

// Viewport content: the viewport-scoped owner of the projection subscription
// (subscribed when the stream viewport opens, unsubscribed when it
// closes). The header and the projection panes both read the cache this
// subscription fills: the header directly, a pane via useRunStatus (the
// FlexLayout factory memoizes tab content, so props do not reach it).
//
// The panes come from the archetype, not from this file: the stream's instance
// names the archetype, and the archetype names the projections. The browser
// never decides what a stream projects.
export function ViewportContent({ stream, promoted }: ViewportContentProps) {
  const { data: instance } = useInstance(stream.instanceRef ?? '');
  const archetypeId = instance?.archetypeRef ?? '';
  const { data: archetype } = useArchetype(archetypeId);

  const projections = archetype?.projections ?? [];
  const model = useMemo(
    () => createViewportModel(stream.id, projections),
    // The projection list is the model's input; compare by value so a refetched
    // archetype carrying the same list does not rebuild the layout.
    // eslint-disable-next-line react-hooks/exhaustive-deps
    [stream.id, projections.join('\u0000')],
  );

  // The subscription fills the cache; the status is read from the projection's
  // own entry, which every push updates. Reading the subscribe result instead
  // would freeze the header at the state the viewport opened with.
  useProjectionState(stream.id);
  const runStatus = useRunStatus(stream.id, STATUS_PROJECTION_ID);
  const assistantName = instance?.name ?? 'Assistant';

  return (
    <div className="viewport-content">
      <ViewportHeader stream={stream} promoted={promoted} runStatus={runStatus} />
      <div className="viewport-flexlayout">
        <Layout
          model={model}
          onRenderTab={(node: TabNode, renderValues: ITabRenderValues) => {
            renderTabIcon(node, renderValues);

            // Unsaved-changes indicator on the stream config pane tab.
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
                  projectionId={node.getConfig()?.projectionId ?? STATUS_PROJECTION_ID}
                  instanceRef={stream.instanceRef}
                  assistantName={assistantName}
                />
              );
            }
            if (component === TabComponents.projection) {
              return (
                <div className="pane-placeholder">
                  Projection {node.getConfig()?.projectionId} has no renderer yet.
                </div>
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
