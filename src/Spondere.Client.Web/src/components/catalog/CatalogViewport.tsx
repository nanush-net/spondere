import { Layout, Actions, type ITabRenderValues, type TabNode } from 'flexlayout-react';
import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { createCatalogModel } from '../../layout/catalogModel';
import { renderTabIcon } from '../shell/tabIcons';
import { TabComponents } from '../../layout/tabComponents';
import { CatalogInstances } from './CatalogInstances';
import { CatalogArchetypes } from './CatalogArchetypes';
import { CatalogPools } from './CatalogPools';
import type { EventStream, Promoted } from '../../types/wire';

interface CatalogViewportProps {
  onOpenStream: (stream: EventStream, promoted: Promoted) => void;
  onOpenConfig: (instanceId: string, archetypeId: string, title: string) => void;
  onOpenArchetypeEditor: (archetypeId: string, name: string) => void;
}

// Catalog viewport content (outer tab). No viewport-level header - the surface
// is an inner FlexLayout whose tabs the user can dock and organize, the same
// treatment as the admin viewport. The catalog is the browse surface for all
// instances and archetypes, including ones not promoted to the roster
// Its data comes from the catalog queries, not the roster.
//
// It owns cross-pane navigation: clicking an instance's archetype chip switches
// to the Archetypes pane and highlights that archetype; clicking an archetype's
// instance switches to the Instances pane and highlights it. The viewport stays
// mounted while its inner panes switch, so highlight state lives here.
// How long a navigation highlight blinks before it clears.
const HIGHLIGHT_MS = 2000;

export function CatalogViewport({
  onOpenStream,
  onOpenConfig,
  onOpenArchetypeEditor,
}: CatalogViewportProps) {
  const model = useMemo(() => createCatalogModel(), []);
  const [highlightedArchetypeId, setHighlightedArchetypeId] = useState<string | null>(null);
  const [highlightedInstanceId, setHighlightedInstanceId] = useState<string | null>(null);
  const archetypeTimer = useRef<number | null>(null);
  const instanceTimer = useRef<number | null>(null);

  // Clear pending highlight timers on unmount (tab close mid-highlight).
  useEffect(() => {
    return () => {
      if (archetypeTimer.current !== null) window.clearTimeout(archetypeTimer.current);
      if (instanceTimer.current !== null) window.clearTimeout(instanceTimer.current);
    };
  }, []);

  const showArchetype = useCallback(
    (archetypeId: string) => {
      setHighlightedArchetypeId(archetypeId);
      model.doAction(Actions.selectTab('catalog-archetypes'));
      if (archetypeTimer.current !== null) window.clearTimeout(archetypeTimer.current);
      archetypeTimer.current = window.setTimeout(() => setHighlightedArchetypeId(null), HIGHLIGHT_MS);
    },
    [model],
  );

  const showInstance = useCallback(
    (instanceId: string) => {
      setHighlightedInstanceId(instanceId);
      model.doAction(Actions.selectTab('catalog-instances'));
      if (instanceTimer.current !== null) window.clearTimeout(instanceTimer.current);
      instanceTimer.current = window.setTimeout(() => setHighlightedInstanceId(null), HIGHLIGHT_MS);
    },
    [model],
  );

  const showInstances = useCallback(() => {
    model.doAction(Actions.selectTab('catalog-instances'));
  }, [model]);

  return (
    <div className="viewport-content">
      <div className="viewport-flexlayout">
        <Layout
          model={model}
          onRenderTab={(node: TabNode, renderValues: ITabRenderValues) => {
            renderTabIcon(node, renderValues);
          }}
          factory={(node) => {
            const component = node.getComponent();

            if (component === TabComponents.catalogInstances) {
              return (
                <div className="catalog-pane">
                  <CatalogInstances
                    onOpenStream={onOpenStream}
                    onOpenConfig={onOpenConfig}
                    onOpenArchetype={showArchetype}
                    highlightedInstanceId={highlightedInstanceId}
                  />
                </div>
              );
            }

            if (component === TabComponents.catalogArchetypes) {
              return (
                <div className="catalog-pane">
                  <CatalogArchetypes
                    onInstanceCreated={showInstances}
                    onOpenInstance={showInstance}
                    highlightedArchetypeId={highlightedArchetypeId}
                    onOpenArchetypeEditor={onOpenArchetypeEditor}
                  />
                </div>
              );
            }

            if (component === TabComponents.catalogPools) {
              return (
                <div className="catalog-pane">
                  <CatalogPools />
                </div>
              );
            }

            return <div>Unknown component: {component}</div>;
          }}
        />
      </div>
    </div>
  );
}
