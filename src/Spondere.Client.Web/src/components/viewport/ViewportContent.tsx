import { Layout, type ITabRenderValues, type TabNode, type IJsonModel } from 'flexlayout-react';
import { useMemo, useRef, useEffect } from 'react';
import { createViewportModel } from '../../layout/viewportModel';
import { fromJsonSafe, reconcilePanes } from '../../layout/layoutPersistence';
import { renderTabIcon } from '../shell/tabIcons';
import { useProjectionState } from '../../queries/useProjectionState';
import { useRunStatus } from '../../queries/useRunStatus';
import { useRoster } from '../../queries/useRoster';
import { useInstance } from '../../queries/useInstance';
import { useArchetype } from '../../queries/useArchetype';
import { useSavePaneLayout } from '../../queries/useSavePaneLayout';
import type { EventStream } from '../../types/entities';
import { scopeKey } from '../../lib/scopeKey';
import { ViewportHeader } from './ViewportHeader';
import { TabComponents } from '../../layout/tabComponents';
import { ChatView } from '../chat/ChatView';
import { StreamConfigPage } from '../config/StreamConfigPage';
import { ConfigUnsavedDot } from '../ui/UnsavedDot';
import { LiveCanvasPane } from '../canvas/LiveCanvasPane';
import { EventsPane } from '../events/EventsPane';
import { GateHoldModal } from '../gate/GateHoldModal';

interface ViewportContentProps {
  streamId: string;
}

// The projection whose run status the header shows. A stream runs one projection
// per id and the chat projection is the one that carries a run, so its status is
// the stream's status. A stream without it shows none.
const STATUS_PROJECTION_ID = 'chat';

// A stream viewport tab. The tab's config carries the stream id and nothing
// else, so the stream is resolved here from the roster - the surface that owns
// it. A stream that is gone renders nothing; the tab is pruned with it.
export function ViewportContent({ streamId }: ViewportContentProps) {
  const { data: roster } = useRoster();
  const stream = roster?.streams.find((candidate) => candidate.id === streamId);

  if (!stream) return null;

  return <ViewportBody stream={stream} />;
}

// Viewport content: the viewport-scoped owner of the projection subscription
// (subscribed when the stream viewport opens, unsubscribed when it
// closes). The header and the projection panes both read the cache this
// subscription fills: the header directly, a pane via useRunStatus (the
// FlexLayout factory memoizes tab content, so props do not reach it).
//
// The panes come from the archetype, not from this file: the stream's instance
// names the archetype, and the archetype names the projections. The browser
// never decides what a stream projects.
function ViewportBody({ stream }: { stream: EventStream }) {
  // Chained fetches: the instance query idles while the roster has no stream
  // match, and the archetype query idles while the instance carries no
  // archetypeRef. No empty-id hub call ever leaves the browser.
  const { data: instance } = useInstance(stream.instanceRef);
  const archetypeId = instance?.archetypeRef;
  const { data: archetype, isFetched: archetypeFetched } = useArchetype(archetypeId);

  // The saved arrangement is captured once, on the first build, and never read
  // again. A roster refetch - a reconnect, for instance - delivers a new stream
  // object carrying the arrangement as last saved; reading it here would reset
  // the panes on screen to that saved state, throwing away whatever the user
  // has arranged since.
  const savedLayoutRef = useRef<IJsonModel | null | undefined>(undefined);

  // The projection list arrives from the archetype query, so it is stable until
  // that query refetches. Held here so the reconcile effect does not re-run on
  // every render over a fresh empty array.
  const projections = useMemo(() => archetype?.projections ?? [], [archetype]);
  const projectionKey = projections.join('\u0000');

  // Built once per stream, never rebuilt. A rebuild would re-apply the saved
  // arrangement over the one on screen, so a projection list that changes after
  // an archetype edit reaches the model through reconcile instead.
  //
  // The build waits for the archetype query to settle. On first render the
  // projections are still empty, and a model built from them would be replaced a
  // frame later - throwing away the arrangement restored into it. A failed fetch
  // settles too: the viewport then builds with no projection panes rather than
  // rendering nothing.
  const model = useMemo(() => {
    if (!archetypeFetched) return null;

    savedLayoutRef.current = stream.paneLayout ? fromJsonSafe(stream.paneLayout) : null;
    return createViewportModel(stream.id, projections, savedLayoutRef.current ?? undefined);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [archetypeFetched, stream.id]);

  // addTab and deleteTab fire onModelChange, so reconcile must not save its own
  // output back over the arrangement it was given.
  const reconcilingRef = useRef(false);

  // Reconcile against what the archetype declares now, so an archetype edit
  // lands in an open viewport. Also covers the first build: a restored
  // arrangement is made to match the declared panes before it is shown.
  useEffect(() => {
    if (!model || !archetypeFetched) return;

    reconcilingRef.current = true;
    try {
      reconcilePanes(model, stream.id, projections);
    } finally {
      reconcilingRef.current = false;
    }
  }, [model, archetypeFetched, stream.id, projectionKey, projections]);

  // The subscription fills the cache; the status is read from the projection's
  // own entry, which every push updates. Reading the subscribe result instead
  // would freeze the header at the state the viewport opened with.
  useProjectionState(stream.id);
  const runStatus = useRunStatus(stream.id, STATUS_PROJECTION_ID);
  const assistantName = instance?.name ?? 'Assistant';
  const savePaneLayout = useSavePaneLayout(stream.id);

  if (!model) return null;

  return (
    <div className="viewport-content">
      <ViewportHeader stream={stream} runStatus={runStatus} />
      <GateHoldModal streamId={stream.id} />
      <div className="viewport-flexlayout">
        <Layout
          model={model}
          onModelChange={() => {
            if (reconcilingRef.current) return;
            savePaneLayout(model);
          }}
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
            if (component === TabComponents.events) {
              return (
                <EventsPane
                  streamId={stream.id}
                  projectionId={node.getConfig()?.projectionId ?? 'events'}
                  archetypeId={archetypeId}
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
