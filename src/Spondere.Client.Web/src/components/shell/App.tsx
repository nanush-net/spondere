import {
  Layout,
  Actions,
  DockLocation,
  TabNode,
  type Model,
  type ITabRenderValues,
} from 'flexlayout-react';
import { useState, useCallback, useRef, useEffect } from 'react';
import { TooltipProvider } from '@radix-ui/react-tooltip';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { TopBar } from './TopBar';
import { IconBar } from './IconBar';
import { RosterPanel } from '../roster/RosterPanel';
import { StatusBar } from './StatusBar';
import { ViewportContent } from '../viewport/ViewportContent';
import { ViewportTabSync } from '../viewport/ViewportTabSync';
import { ConfigPage } from '../config/ConfigPage';
import { UnsavedDot } from '../ui/UnsavedDot';
import { AdminViewport } from '../admin/AdminViewport';
import { CatalogViewport } from '../catalog/CatalogViewport';
import { ArchetypeEditorViewport } from '../canvas/ArchetypeEditorViewport';
import { TAB_ICONS } from './tabIcons';
import { createOuterModel } from '../../layout/outerModel';
import { HubProvider, useHubs } from '../../connection/HubContext';
import { useRoster } from '../../queries/useRoster';
import { useUIStore } from '../../store/uiStore';
import type { EventStream, Promoted } from '../../types/wire';
import '../../styles/global.css';

export function App() {
  const [activePanel, setActivePanel] = useState('roster');
  const [model] = useState<Model>(() => createOuterModel());
  const modelRef = useRef(model);
  modelRef.current = model;
  const [queryClient] = useState(
    () =>
      new QueryClient({
        defaultOptions: {
          queries: {
            staleTime: Infinity,
            refetchOnWindowFocus: false,
          },
        },
      }),
  );

  const setActiveStream = useUIStore((s) => s.setActiveStream);

  const handlePanelChange = useCallback((panel: string) => {
    setActivePanel(panel);
    if (panel === 'roster') {
      modelRef.current.doAction(Actions.selectTab('roster-tab'));
    }
  }, []);

  // Open a viewport tab for a stream. If the tab already exists, select it.
  // The stream and promoted data are passed via the tab config for the
  // factory to read when rendering.
  const openViewport = useCallback((stream: EventStream, promoted: Promoted) => {
    const tabId = `stream-${stream.id}`;
    const existing = modelRef.current.getNodeById(tabId);

    if (existing) {
      modelRef.current.doAction(Actions.selectTab(tabId));
    } else {
      // The outer model starts with one empty tabset. Use it (or the active
      // one if the user has been interacting) as the drop target.
      const activeTabset = modelRef.current.getActiveTabset();
      const tabsetId = activeTabset?.getId()
        ?? modelRef.current.getRootRow()?.getChildren()[0]?.getId();

      if (!tabsetId) return;

      modelRef.current.doAction(
        Actions.addTab(
          {
            type: 'tab',
            name: stream.name,
            component: 'viewport',
            id: tabId,
            config: { stream, promoted },
          },
          tabsetId,
          DockLocation.CENTER,
          -1,
        ),
      );
    }

    setActiveStream(stream.id);
  }, [setActiveStream]);

  // Open an instance config viewport (outer tab). One tab per instance.
  const openConfigViewport = useCallback(
    (instanceId: string, archetypeId: string, title: string) => {
      const tabId = `config-${instanceId}`;
      const existing = modelRef.current.getNodeById(tabId);

      if (existing) {
        modelRef.current.doAction(Actions.selectTab(tabId));
        return;
      }

      const activeTabset = modelRef.current.getActiveTabset();
      const tabsetId =
        activeTabset?.getId() ?? modelRef.current.getRootRow()?.getChildren()[0]?.getId();
      if (!tabsetId) return;

      modelRef.current.doAction(
        Actions.addTab(
          {
            type: 'tab',
            name: `Config: ${title}`,
            component: 'config',
            id: tabId,
            config: { instanceId, archetypeId, title },
          },
          tabsetId,
          DockLocation.CENTER,
          -1,
        ),
      );
    },
    [],
  );

  // Open the admin viewport (outer tab). Single tab.
  const openAdminViewport = useCallback(() => {
    const tabId = 'admin';
    const existing = modelRef.current.getNodeById(tabId);

    if (existing) {
      modelRef.current.doAction(Actions.selectTab(tabId));
      return;
    }

    const activeTabset = modelRef.current.getActiveTabset();
    const tabsetId =
      activeTabset?.getId() ?? modelRef.current.getRootRow()?.getChildren()[0]?.getId();
    if (!tabsetId) return;

    modelRef.current.doAction(
      Actions.addTab(
        { type: 'tab', name: 'Admin', component: 'admin', id: tabId },
        tabsetId,
        DockLocation.CENTER,
        -1,
      ),
    );
  }, []);

  // Open the catalog viewport (outer tab). Single tab. Same pattern as admin.
  const openCatalogViewport = useCallback(() => {
    const tabId = 'catalog';
    const existing = modelRef.current.getNodeById(tabId);

    if (existing) {
      modelRef.current.doAction(Actions.selectTab(tabId));
      return;
    }

    const activeTabset = modelRef.current.getActiveTabset();
    const tabsetId =
      activeTabset?.getId() ?? modelRef.current.getRootRow()?.getChildren()[0]?.getId();
    if (!tabsetId) return;

    modelRef.current.doAction(
      Actions.addTab(
        { type: 'tab', name: 'Catalog', component: 'catalog', id: tabId },
        tabsetId,
        DockLocation.CENTER,
        -1,
      ),
    );
  }, []);

  // Open the archetype editor (outer tab). One tab per archetype; a new
  // archetype gets a generated id (isNew) and no saved entity.
  const openArchetypeEditor = useCallback(
    (archetypeId: string, name: string, isNew?: boolean) => {
      const tabId = `editor-${archetypeId}`;
      const existing = modelRef.current.getNodeById(tabId);

      if (existing) {
        modelRef.current.doAction(Actions.selectTab(tabId));
        return;
      }

      const activeTabset = modelRef.current.getActiveTabset();
      const tabsetId =
        activeTabset?.getId() ?? modelRef.current.getRootRow()?.getChildren()[0]?.getId();
      if (!tabsetId) return;

      modelRef.current.doAction(
        Actions.addTab(
          {
            type: 'tab',
            name: name || 'New Archetype',
            component: 'archetype-editor',
            id: tabId,
            config: { archetypeId, isNew: isNew ?? false },
          },
          tabsetId,
          DockLocation.CENTER,
          -1,
        ),
      );
    },
    [],
  );

  return (
    <QueryClientProvider client={queryClient}>
      <HubProvider queryClient={queryClient}>
        <AutoLanding openViewport={openViewport} />
        <TooltipProvider delayDuration={400}>
          <div className="app-shell">
            <TopBar />
            <div className="app-shell-middle">
              <IconBar
                activePanel={activePanel}
                onPanelChange={handlePanelChange}
                onOpenCatalog={openCatalogViewport}
                onOpenAdmin={openAdminViewport}
                avatarInitials="MT"
              />
              <div className="app-shell-flexlayout">
                <Layout
                  model={model}
                  onRenderTab={(node: TabNode, renderValues: ITabRenderValues) => {
                    const Icon = TAB_ICONS[node.getComponent() ?? ''];
                    if (Icon) renderValues.leading = <Icon size={12} />;

                    // Unsaved-changes indicator on the config viewport tab
                    // (D-CS-053). The dot subscribes to the store itself, so it
                    // updates without re-rendering the layout.
                    const config = node.getConfig();
                    if (node.getComponent() === 'config' && config?.instanceId) {
                      renderValues.buttons.push(
                        <UnsavedDot key="unsaved" scopeKey={`instance:${config.instanceId}`} />,
                      );
                    }
                  }}
                  onAuxMouseClick={(node, event) => {
                    // Middle-click closes a viewport tab (the same as the X).
                    // Only the outer layout wires this - pane tabs inside a
                    // viewport are untouched. Non-closeable tabs (the roster
                    // border) are skipped.
                    if (event.button !== 1) return;
                    if (node instanceof TabNode && node.isCloseable()) {
                      model.doAction(Actions.deleteTab(node.getId()));
                    }
                  }}
                  factory={(node) => {
                    const component = node.getComponent();

                    if (component === 'roster') {
                      return (
                        <RosterPanel
                          onOpenStream={openViewport}
                          onOpenConfig={openConfigViewport}
                        />
                      );
                    }

                    if (component === 'viewport') {
                      const config = node.getConfig();
                      if (config?.stream && config?.promoted) {
                        return (
                          <ViewportContent
                            stream={config.stream}
                            promoted={config.promoted}
                          />
                        );
                      }
                    }

                    if (component === 'config') {
                      const config = node.getConfig();
                      if (config?.instanceId && config?.archetypeId) {
                        return (
                          <ConfigPage
                            mode="instance"
                            instanceId={config.instanceId}
                            archetypeId={config.archetypeId}
                            title={config.title}
                          />
                        );
                      }
                    }

                    if (component === 'admin') {
                      return <AdminViewport />;
                    }

                    if (component === 'catalog') {
                      return (
                        <CatalogViewport
                          onOpenStream={openViewport}
                          onOpenConfig={openConfigViewport}
                          onOpenArchetypeEditor={openArchetypeEditor}
                        />
                      );
                    }

                    if (component === 'archetype-editor') {
                      const config = node.getConfig();
                      if (config?.archetypeId) {
                        return (
                          <ArchetypeEditorViewport
                            archetypeId={config.archetypeId}
                            isNew={config.isNew}
                          />
                        );
                      }
                    }

                    return <div>Unknown component: {component}</div>;
                  }}
                />
              </div>
            </div>
            <ViewportTabSync model={model} />
            <StatusBar />
          </div>
        </TooltipProvider>
      </HubProvider>
    </QueryClientProvider>
  );
}

// First-run auto-landing (D-UI-008, invariant 5). Runs once per session: if
// there is no persisted UI state and promoted entries exist, create a stream
// for the first promoted instance and open its viewport. Lives inside
// HubProvider so it can read the roster and reach the hub. Interim - replaced
// by layout save/load in a future step. Renders nothing.
function AutoLanding({
  openViewport,
}: {
  openViewport: (stream: EventStream, promoted: Promoted) => void;
}) {
  const { roster } = useHubs();
  const { data: rosterData } = useRoster();
  const landedRef = useRef(false);

  useEffect(() => {
    if (landedRef.current) return;
    if (!rosterData || rosterData.promoted.length === 0) return;

    // First-run check: no persisted UI state in sessionStorage. zustand's
    // persist does not write the key until the first state change, so a fresh
    // session (first run or cleared storage) has no "spondere-ui" entry.
    if (sessionStorage.getItem("spondere-ui") !== null) {
      landedRef.current = true;
      return;
    }

    landedRef.current = true;
    const firstPromoted = rosterData.promoted[0];
    void roster
      .invoke<EventStream>("CreateStream", "First run", firstPromoted.instanceRef)
      .then((stream) => openViewport(stream, firstPromoted));
  }, [rosterData, roster, openViewport]);

  return null;
}