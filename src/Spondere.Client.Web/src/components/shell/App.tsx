import {
  Layout,
  Actions,
  DockLocation,
  TabNode,
  type IJsonTabNode,
  type Model,
  type ITabRenderValues,
} from 'flexlayout-react';
import { useState, useCallback, useRef, useEffect } from 'react';
import { TooltipProvider } from '@radix-ui/react-tooltip';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { TopBar } from './TopBar';
import { IconBar } from './IconBar';
import { CATALOG_ENTITIES, type CatalogEntity } from './catalogEntities';
import { RosterPanel } from '../roster/RosterPanel';
import { StatusBar } from './StatusBar';
import { ViewportContent } from '../viewport/ViewportContent';
import { ViewportTabSync } from '../viewport/ViewportTabSync';
import { InstanceConfigPage } from '../config/InstanceConfigPage';
import { ConfigUnsavedDot, ArchetypeUnsavedDot } from '../ui/UnsavedDot';
import { AdminViewport } from '../admin/AdminViewport';
import { ArchetypesViewport } from '../catalog/ArchetypesViewport';
import { InstancesViewport } from '../catalog/InstancesViewport';
import { PoolsViewport } from '../catalog/PoolsViewport';
import { ArchetypeEditorViewport } from '../canvas/ArchetypeEditorViewport';
import { renderTabIcon } from './tabIcons';
import { CloseGuardHost } from './CloseGuardHost';
import { CrashDraftRecovery } from '../canvas/CrashDraftRecovery';
import { createOuterModel } from '../../layout/outerModel';
import { TabComponents } from '../../layout/tabComponents';
import { useCatalogNavStore } from '../../store/catalogNavStore';
import { scopeKey } from '../../lib/scopeKey';
import { HubProvider, useHubs } from '../../connection/HubContext';
import { useRoster } from '../../queries/useRoster';
import type { EventStream, Promoted } from '../../types/wire';
import '../../styles/global.css';

// Find-or-create a FlexLayout tab. If the tab exists, select it. Otherwise add
// it to the active tabset (or the first tabset). No-op when no tabset exists.
function openTab(model: Model, tab: IJsonTabNode): void {
  const tabId = tab.id ?? '';
  if (tabId) {
    const existing = model.getNodeById(tabId);
    if (existing) {
      model.doAction(Actions.selectTab(tabId));
      return;
    }
  }

  const activeTabset = model.getActiveTabset();
  const tabsetId =
    activeTabset?.getId() ?? model.getRootRow()?.getChildren()[0]?.getId();
  if (!tabsetId) return;

  model.doAction(Actions.addTab(tab, tabsetId, DockLocation.CENTER, -1));
}

// Whether the roster border tab is currently shown. FlexLayout hides a border
// tab by deselecting it (the tab element gets display: none); selecting it
// shows the border. Derived from the model, never stored as its own flag.
function isRosterVisible(model: Model): boolean {
  const node = model.getNodeById('roster-tab');
  return node instanceof TabNode && node.isSelected();
}

// Tab id of the admin viewport. One tab, stable id.
const ADMIN_TAB_ID = 'admin';

// The selected outer tab's id. Every destination in the icon strip is an outer
// tab, so one value drives all of their active states - and it follows every
// path in: icon click, tab click, or a cross-pane jump. Derived from the model,
// never stored as its own flag.
function selectedTabId(model: Model): string | null {
  return model.getActiveTabset()?.getSelectedNode()?.getId() ?? null;
}

export function App() {
  const [model] = useState<Model>(() => createOuterModel());
  const modelRef = useRef(model);
  modelRef.current = model;
  // The one close path. CloseGuardHost fills this with the guard's close
  // request; the Layout's onAction and the middle-click handler both call it.
  const closeRequestRef = useRef<((tabId: string) => void) | null>(null);
  const getModel = useCallback(() => modelRef.current, []);
  const [rosterVisible, setRosterVisible] = useState(() => isRosterVisible(model));
  const [selectedTab, setSelectedTab] = useState<string | null>(() => selectedTabId(model));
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

  // Toggle the roster border. selectTab flips the border's selected tab between
  // shown and hidden.
  const toggleRoster = useCallback(() => {
    modelRef.current.doAction(Actions.selectTab('roster-tab'));
  }, []);

  // Re-derive roster visibility and the selected tab after every layout action
  // (selectTab toggles the border). setState bails when the value is unchanged,
  // so this stays cheap.
  const handleModelChange = useCallback(() => {
    setRosterVisible(isRosterVisible(modelRef.current));
    setSelectedTab(selectedTabId(modelRef.current));
  }, []);

  // Open a viewport tab for a stream. If the tab already exists, select it.
  // The stream and promoted data are passed via the tab config for the
  // factory to read when rendering.
  const openViewport = useCallback((stream: EventStream, promoted: Promoted) => {
    openTab(modelRef.current, {
      type: 'tab',
      name: stream.name,
      component: TabComponents.viewport,
      id: `stream-${stream.id}`,
      config: { stream, promoted },
    });
  }, []);

  // Open an instance config viewport (outer tab). One tab per instance.
  const openConfigViewport = useCallback(
    (instanceId: string, archetypeId: string, title: string) => {
      openTab(modelRef.current, {
        type: 'tab',
        name: `Config: ${title}`,
        component: TabComponents.config,
        id: `config-${instanceId}`,
        config: { instanceId, archetypeId, title },
      });
    },
    [],
  );

  // Open the admin viewport (outer tab). Single tab.
  const openAdminViewport = useCallback(() => {
    openTab(modelRef.current, {
      type: 'tab',
      name: 'Admin',
      component: TabComponents.admin,
      id: ADMIN_TAB_ID,
    });
  }, []);

  // Open a catalog entity's viewport (outer tab). One tab per entity; the tab
  // id is stable, so a second click selects the open tab rather than adding a
  // duplicate. The catalog itself is not a tab - the entity is the surface.
  const openCatalogEntity = useCallback((entity: CatalogEntity) => {
    openTab(modelRef.current, {
      type: 'tab',
      name: entity.label,
      component: entity.component,
      id: entity.tabId,
    });
  }, []);

  // Cross-pane navigation: from an instance to its archetype. Switches to the
  // Archetypes viewport and blinks the row, so the destination is findable.
  const showArchetype = useCallback((archetypeId: string) => {
    const entity = CATALOG_ENTITIES.find(
      (candidate) => candidate.component === TabComponents.catalogArchetypes,
    );
    if (!entity) return;

    openCatalogEntity(entity);
    useCatalogNavStore.getState().highlightArchetype(archetypeId);
  }, [openCatalogEntity]);

  // Switch to the Instances viewport scoped to one archetype. The filter is
  // set before the tab opens, so the destination renders already scoped rather
  // than flashing the full list first.
  const showInstancesOfArchetype = useCallback(
    (archetypeId: string) => {
      const entity = CATALOG_ENTITIES.find(
        (candidate) => candidate.component === TabComponents.catalogInstances,
      );
      if (!entity) return;

      useCatalogNavStore.getState().setInstanceFilters([archetypeId]);
      openCatalogEntity(entity);
    },
    [openCatalogEntity],
  );

  // Open the archetype editor (outer tab). One tab per archetype; the entity
  // already exists before the editor opens.
  const openArchetypeEditor = useCallback(
    (archetypeId: string, name: string) => {
      openTab(modelRef.current, {
        type: 'tab',
        name: name || 'Untitled',
        component: TabComponents.archetypeEditor,
        id: `editor-${archetypeId}`,
        config: { archetypeId },
      });
    },
    [],
  );

  return (
    <QueryClientProvider client={queryClient}>
      <HubProvider queryClient={queryClient}>
        <CloseGuardHost getModel={getModel} closeRequestRef={closeRequestRef} />
        <CrashDraftRecovery
          onOpenEditor={(archetypeId, name) => openArchetypeEditor(archetypeId, name)}
        />
        <AutoLanding openViewport={openViewport} />
        <TooltipProvider delayDuration={400}>
          <div className="app-shell">
            <TopBar />
            <div className="app-shell-middle">
              <IconBar
                rosterVisible={rosterVisible}
                onToggleRoster={toggleRoster}
                selectedTabId={selectedTab}
                onOpenCatalogEntity={openCatalogEntity}
                onOpenAdmin={openAdminViewport}
                avatarInitials="MT"
              />
              <div className="app-shell-flexlayout">
                <Layout
                  model={model}
                  onAction={(action) => {
                    // Every tab close routes through the one guard: halt the
                    // action here, the guard closes (or prompts) instead.
                    if (action.type === Actions.DELETE_TAB) {
                      closeRequestRef.current?.(action.data.node);
                      return undefined;
                    }
                    return action;
                  }}
                  onModelChange={handleModelChange}
                  onRenderTab={(node: TabNode, renderValues: ITabRenderValues) => {
                    renderTabIcon(node, renderValues);

                    // Unsaved-changes indicator on the config viewport tab.
                    // The dot subscribes to the store itself, so it
                    // updates without re-rendering the layout.
                    const config = node.getConfig();
                    if (node.getComponent() === TabComponents.config && config?.instanceId) {
                      renderValues.buttons.push(
                        <ConfigUnsavedDot key="unsaved" scopeKey={scopeKey('instance', config.instanceId)} />,
                      );
                    }

                    // Unsaved-changes indicator on the archetype editor tab - the
                    // same dot, reading the editor document's dirty flag.
                    if (node.getComponent() === TabComponents.archetypeEditor && config?.archetypeId) {
                      renderValues.buttons.push(
                        <ArchetypeUnsavedDot key="unsaved" editorKey={config.archetypeId} />,
                      );
                    }
                  }}
                  onAuxMouseClick={(node, event) => {
                    // Middle-click closes a viewport tab (the same as the X).
                    // Only the outer layout wires this - pane tabs inside a
                    // stream viewport are untouched. Non-closeable tabs (the
                    // roster border) are skipped.
                    if (event.button !== 1) return;
                    if (node instanceof TabNode && node.isCloseable()) {
                      closeRequestRef.current?.(node.getId());
                    }
                  }}
                  factory={(node) => {
                    const component = node.getComponent();

                    if (component === TabComponents.roster) {
                      return (
                        <RosterPanel
                          onOpenStream={openViewport}
                          onOpenConfig={openConfigViewport}
                        />
                      );
                    }

                    if (component === TabComponents.viewport) {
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

                    if (component === TabComponents.config) {
                      const config = node.getConfig();
                      if (config?.instanceId && config?.archetypeId) {
                        return (
                          <InstanceConfigPage
                            instanceId={config.instanceId}
                            archetypeId={config.archetypeId}
                            title={config.title}
                            onOpenArchetype={openArchetypeEditor}
                          />
                        );
                      }
                    }

                    if (component === TabComponents.admin) {
                      return <AdminViewport />;
                    }

                    if (component === TabComponents.catalogArchetypes) {
                      return (
                        <ArchetypesViewport
                          onShowInstancesOfArchetype={showInstancesOfArchetype}
                          onOpenArchetypeEditor={openArchetypeEditor}
                        />
                      );
                    }

                    if (component === TabComponents.catalogInstances) {
                      return (
                        <InstancesViewport
                          onOpenStream={openViewport}
                          onOpenConfig={openConfigViewport}
                          onOpenArchetype={showArchetype}
                        />
                      );
                    }

                    if (component === TabComponents.catalogPools) {
                      return <PoolsViewport />;
                    }

                    if (component === TabComponents.archetypeEditor) {
                      const config = node.getConfig();
                      if (config?.archetypeId) {
                        return (
                          <ArchetypeEditorViewport
                            archetypeId={config.archetypeId}
                            onOpenEditor={openArchetypeEditor}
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

// First-run auto-landing. If the roster has no streams
// yet and promoted entries exist, create a stream for the first promoted
// instance and open its viewport. Streams are the durable signal: once any
// stream exists this is not a first run. Lives inside HubProvider so it can
// read the roster and reach the hub. Interim - replaced by layout save/load.
// Renders nothing.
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
    if (rosterData.streams.length > 0) {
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
