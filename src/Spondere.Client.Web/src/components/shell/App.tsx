import { Actions, TabNode, type Model } from 'flexlayout-react';
import { useState, useCallback, useRef, useEffect, useMemo } from 'react';
import { TooltipProvider } from '@radix-ui/react-tooltip';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { TopBar } from './TopBar';
import { IconBar } from './IconBar';
import { CATALOG_ENTITIES, type CatalogEntity } from './catalogEntities';
import { StatusBar } from './StatusBar';
import { ViewportTabSync } from '../viewport/ViewportTabSync';
import { OuterLayout } from './OuterLayout';
import { NavigationProvider, type Navigation } from './NavigationContext';
import { CloseGuardHost } from './CloseGuardHost';
import { TemplateShareFailureModal } from './TemplateShareFailureModal';
import { CrashDraftRecovery } from '../canvas/CrashDraftRecovery';
import { createOuterModel } from '../../layout/outerModel';
import { fromJsonSafe, pruneOuter } from '../../layout/layoutPersistence';
import { openTab } from '../../layout/tabs';
import { TabComponents } from '../../layout/tabComponents';
import { useCatalogNavStore } from '../../store/catalogNavStore';
import { useAuthStore } from '../../store/authStore';
import { HubProvider, useHubs } from '../../connection/HubContext';
import { useRoster } from '../../queries/useRoster';
import { useProjects } from '../../queries/useProjects';
import { useInstances } from '../../queries/useInstances';
import { useArchetypes } from '../../queries/useArchetypes';
import type { EventStream } from '../../types/entities';
import type { EditorLayoutDto } from '../../types/editor';
import type { PreferencesDto } from '../../types/preferences';
import { applyAndCacheTheme, storedTheme, DEFAULT_THEME } from '../../lib/theme';
import '../../styles/global.css';

// Debounce window for the layout save. onModelChange fires per drag frame, so
// the write follows the gesture rather than every step of it.
const LAYOUT_SAVE_DEBOUNCE_MS = 500;

// Whether a sidebar border tab is currently shown. FlexLayout hides a border tab
// by deselecting it (the tab element gets display: none); selecting it shows the
// border. Derived from the model, never stored as its own flag.
function isSidebarTabVisible(model: Model, tabId: string): boolean {
  const node = model.getNodeById(tabId);
  return node instanceof TabNode && node.isSelected();
}

// The mcp, user, and admin tab ids are TabComponents.mcp / .user / .admin.

// The selected outer tab's id. Every destination in the icon strip is an outer
// tab, so one value drives all of their active states - and it follows every
// path in: icon click, tab click, or a cross-pane jump. Derived from the model,
// never stored as its own flag.
function selectedTabId(model: Model): string | null {
  return model.getActiveTabset()?.getSelectedNode()?.getId() ?? null;
}

export function App({ appVersion }: { appVersion: string }) {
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

  return (
    <QueryClientProvider client={queryClient}>
      <HubProvider queryClient={queryClient}>
        <AppShell appVersion={appVersion} />
      </HubProvider>
    </QueryClientProvider>
  );
}

// The shell. It owns the outer layout model: builds it from the saved layout
// once the layout file and the roster are both in, saves it after each change,
// and prunes tabs whose entity is gone. Everything that closes over the model
// lives here, because a model the children hold separately would drift from the
// one being saved.
function AppShell({ appVersion }: { appVersion: string }) {
  const { editor, entity, preferences } = useHubs();
  const role = useAuthStore((s) => s.role);
  const { data: rosterData, isFetched: rosterFetched } = useRoster();
  const { data: instances } = useInstances();
  const { data: archetypes } = useArchetypes();
  const { data: projects } = useProjects();

  const [model, setModel] = useState<Model | null>(null);
  const modelRef = useRef<Model | null>(null);

  // The read settled, so a save can no longer write over a layout it never saw.
  // It is set when the read returns and when it fails, never before: a failed
  // read means this session starts from the factory layout, and the first
  // change the user makes is then worth saving like any other.
  const readSettledRef = useRef(false);
  // addTab and deleteTab fire onModelChange, so prune's own output must not be
  // saved back.
  const suppressSaveRef = useRef(false);
  const saveTimerRef = useRef<number | null>(null);

  const [rosterVisible, setRosterVisible] = useState(false);
  const [projectsVisible, setProjectsVisible] = useState(false);
  const [selectedTab, setSelectedTab] = useState<string | null>(null);
  const closeRequestRef = useRef<((tabId: string) => void) | null>(null);

  // The model exists once this component has rendered its layout. Every caller
  // below runs from a rendered child, so a missing model is a wiring defect.
  const requireModel = useCallback((): Model => {
    const current = modelRef.current;
    if (!current) throw new Error('The shell rendered before its layout model was built.');
    return current;
  }, []);

  // Build the model once, from the saved layout and the roster. The roster is
  // waited on because a restored viewport tab is only known to be renderable
  // once the roster names its stream.
  useEffect(() => {
    if (modelRef.current || !rosterFetched) return;

    const build = (savedLayout: string | null) => {
      const saved = savedLayout ? fromJsonSafe(savedLayout) : null;
      const built = createOuterModel(saved ?? undefined);
      modelRef.current = built;
      setModel(built);
      setRosterVisible(isSidebarTabVisible(built, 'roster-tab'));
      setProjectsVisible(isSidebarTabVisible(built, 'projects-tab'));
      setSelectedTab(selectedTabId(built));
    };

    void editor
      .invoke<EditorLayoutDto | null>('GetEditorLayout')
      .then((saved) => {
        build(saved?.outerLayout ?? null);
        readSettledRef.current = true;
      })
      .catch(() => {
        // The layout could not be read, so this session opens on the factory
        // layout. Saves turn on with it: nothing was read, so there is no saved
        // layout left to protect, and the user's next arrangement is the one
        // worth keeping.
        build(null);
        readSettledRef.current = true;
      });
  }, [editor, rosterFetched]);

  // The inline script in index.html paints with the cached theme before first
  // paint; this reconciles the cache against the preferences file, which is
  // the source of truth. A theme the server no longer knows (e.g. the file was
  // deleted) comes back null and reverts to the default.
  useEffect(() => {
    let cancelled = false;
    preferences
      .invoke<PreferencesDto>('GetPreferences')
      .then((prefs) => {
        if (cancelled) return;
        const target = prefs?.theme ?? DEFAULT_THEME;
        if (target !== storedTheme()) applyAndCacheTheme(target);
      })
      .catch((error) => console.error('GetPreferences failed:', error));
    return () => {
      cancelled = true;
    };
  }, [preferences]);

  // Drop tabs whose stream, instance, or archetype is gone. Runs by action, once
  // per data arrival and once when the model lands; FlexLayout removes a tabset
  // emptied by a delete.
  useEffect(() => {
    if (!model || !rosterData || !instances || !archetypes || !projects) return;

    suppressSaveRef.current = true;
    try {
      pruneOuter(model, {
        streamIds: new Set(rosterData.streams.map((stream) => stream.id)),
        instanceIds: new Set(instances.map((instance) => instance.id)),
        archetypeIds: new Set(archetypes.map((archetype) => archetype.id)),
        projectIds: new Set((projects ?? []).map((project) => project.id)),
      });
    } finally {
      suppressSaveRef.current = false;
    }
  }, [model, rosterData, instances, archetypes, projects]);

  useEffect(() => {
    return () => {
      if (saveTimerRef.current !== null) window.clearTimeout(saveTimerRef.current);
    };
  }, []);

  // Re-derive roster visibility and the selected tab after every layout action
  // (selectTab toggles the border). setState bails when the value is unchanged,
  // so this stays cheap. The same callback debounces the save.
  const handleModelChange = useCallback(() => {
    const current = modelRef.current;
    if (!current) return;

    setRosterVisible(isSidebarTabVisible(current, 'roster-tab'));
    setProjectsVisible(isSidebarTabVisible(current, 'projects-tab'));
    setSelectedTab(selectedTabId(current));

    if (!readSettledRef.current || suppressSaveRef.current) return;

    if (saveTimerRef.current !== null) window.clearTimeout(saveTimerRef.current);
    saveTimerRef.current = window.setTimeout(() => {
      saveTimerRef.current = null;
      void editor.invoke('SaveEditorLayout', JSON.stringify(current.toJson()));
    }, LAYOUT_SAVE_DEBOUNCE_MS);
  }, [editor]);

  // Focusing a stream's tab marks its unread flag seen. Covers the three ways
  // a tab ends up focused: it was opened, the user switched to it, and a run
  // finishing while it was already focused. The flag lives on the stream
  // entity; the push clears it everywhere.
  const focusedStreamId = selectedTab?.startsWith('stream-') ? selectedTab.slice('stream-'.length) : null;
  const focusedStreamUnread = focusedStreamId
    ? (rosterData?.streams.find((stream) => stream.id === focusedStreamId)?.unread ?? false)
    : false;
  useEffect(() => {
    if (!focusedStreamId || !focusedStreamUnread) return;
    entity.invoke('SetStreamUnread', focusedStreamId, false).catch((err: unknown) => {
      // The dot stays until the next focus; the flag is still set server-side.
      console.error('SetStreamUnread failed:', err);
    });
  }, [entity, focusedStreamId, focusedStreamUnread]);

  // Toggle the roster border. selectTab flips the border's selected tab between
  // shown and hidden.
  const toggleRoster = useCallback(() => {
    requireModel().doAction(Actions.selectTab('roster-tab'));
  }, [requireModel]);

  // Toggle the projects border tab. The sidebar holds two tabs in one border, so
  // selecting this one shows the pane and hides the roster.
  const toggleProjects = useCallback(() => {
    requireModel().doAction(Actions.selectTab('projects-tab'));
  }, [requireModel]);

  // Open a viewport tab for a stream. If the tab already exists, select it. The
  // config carries the stream id alone: the tab resolves the stream from the
  // roster, so the layout holds no copy of it.
  const openViewport = useCallback(
    (stream: EventStream) => {
      openTab(requireModel(), {
        type: 'tab',
        name: stream.name,
        component: TabComponents.viewport,
        id: `stream-${stream.id}`,
        config: { streamId: stream.id },
      });
    },
    [requireModel],
  );

  // Open a project's detail surface (outer tab). One tab per project; the id is
  // stable, so a second click selects the open tab rather than adding a duplicate.
  const openProject = useCallback(
    (projectId: string, name: string) => {
      openTab(requireModel(), {
        type: 'tab',
        name,
        component: TabComponents.projectDetail,
        id: `project-${projectId}`,
        config: { projectId },
      });
    },
    [requireModel],
  );

  // Open an instance config viewport (outer tab). One tab per instance.
  const openConfigViewport = useCallback(
    (instanceId: string, archetypeId: string, title: string) => {
      openTab(requireModel(), {
        type: 'tab',
        name: `Config: ${title}`,
        component: TabComponents.config,
        id: `config-${instanceId}`,
        config: { instanceId, archetypeId, title },
      });
    },
    [requireModel],
  );

  // Open the admin viewport (outer tab). Single tab. Admin role only - a
  // cosmetic gate on top of the hidden icon; the server enforces the role.
  const openAdminViewport = useCallback(() => {
    if (role !== 'admin') return;
    openTab(requireModel(), {
      type: 'tab',
      name: 'Admin',
      component: TabComponents.admin,
      id: TabComponents.admin,
    });
  }, [requireModel, role]);

  // Open the user (self-service) viewport (outer tab). Single tab.
  const openUserViewport = useCallback(() => {
    openTab(requireModel(), {
      type: 'tab',
      name: 'User',
      component: TabComponents.user,
      id: TabComponents.user,
    });
  }, [requireModel]);

  // Open the MCP viewport (outer tab). Single tab.
  const openMcpViewport = useCallback(() => {
    openTab(requireModel(), {
      type: 'tab',
      name: 'MCP',
      component: TabComponents.mcp,
      id: TabComponents.mcp,
    });
  }, [requireModel]);

  // Open a catalog entity's viewport (outer tab). One tab per entity; the tab
  // id is stable, so a second click selects the open tab rather than adding a
  // duplicate. The catalog itself is not a tab - the entity is the surface.
  const openCatalogEntity = useCallback(
    (entity: CatalogEntity) => {
      openTab(requireModel(), {
        type: 'tab',
        name: entity.label,
        component: entity.component,
        id: entity.tabId,
      });
    },
    [requireModel],
  );

  // Cross-pane navigation: from an instance to its archetype. Switches to the
  // Archetypes viewport and blinks the row, so the destination is findable.
  const showArchetype = useCallback(
    (archetypeId: string) => {
      const entity = CATALOG_ENTITIES.find(
        (candidate) => candidate.component === TabComponents.catalogArchetypes,
      );
      if (!entity) return;

      openCatalogEntity(entity);
      useCatalogNavStore.getState().highlightArchetype(archetypeId);
    },
    [openCatalogEntity],
  );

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
      openTab(requireModel(), {
        type: 'tab',
        name: name || 'Untitled',
        component: TabComponents.archetypeEditor,
        id: `editor-${archetypeId}`,
        config: { archetypeId },
      });
    },
    [requireModel],
  );

  // The shell's destinations, as one value. Every surface beneath reads this
  // rather than receiving callbacks through the components between them. It is
  // memoized because every one of its members is already stable, and a new
  // object each render would re-render every consumer of the context.
  const navigation = useMemo<Navigation>(
    () => ({
      openStream: openViewport,
      openProject,
      openConfig: openConfigViewport,
      openArchetypeEditor,
      showArchetype,
      showInstancesOfArchetype,
    }),
    [
      openViewport,
      openProject,
      openConfigViewport,
      openArchetypeEditor,
      showArchetype,
      showInstancesOfArchetype,
    ],
  );

  // Nothing renders until the model is built, so the layout is restored before
  // the first render rather than being replaced one frame later.
  if (!model) return null;

  return (
    <>
      <CloseGuardHost getModel={requireModel} closeRequestRef={closeRequestRef} />
      <TemplateShareFailureModal />
      <CrashDraftRecovery onOpenEditor={openArchetypeEditor} />
      <AutoLanding openViewport={openViewport} />
      <NavigationProvider navigation={navigation}>
        <TooltipProvider delayDuration={400}>
          <div className="app-shell">
            <TopBar />
            <div className="app-shell-middle">
              <IconBar
                rosterVisible={rosterVisible}
                onToggleRoster={toggleRoster}
                projectsVisible={projectsVisible}
                onToggleProjects={toggleProjects}
                selectedTabId={selectedTab}
                onOpenCatalogEntity={openCatalogEntity}
                onOpenMcp={openMcpViewport}
                onOpenUser={openUserViewport}
                onOpenAdmin={openAdminViewport}
              />
              <div className="app-shell-flexlayout">
                <OuterLayout
                  model={model}
                  closeRequestRef={closeRequestRef}
                  onModelChange={handleModelChange}
                />
              </div>
            </div>
            <ViewportTabSync model={model} />
            <StatusBar appVersion={appVersion} />
          </div>
        </TooltipProvider>
      </NavigationProvider>
    </>
  );
}

// First-run auto-landing. If the roster has no streams
// yet and promoted entries exist, create a stream for the first promoted
// instance and open its viewport. Streams are the durable signal: once any
// stream exists this is not a first run. Lives inside HubProvider so it can
// read the roster and reach the hub. Renders nothing.
//
// The stream needs a project, and a first run has nobody to ask. It resolves the
// default project - the first in the list, which the first sign-in created - and
// creates silently. Every interactive creation prompts instead.
function AutoLanding({
  openViewport,
}: {
  openViewport: (stream: EventStream) => void;
}) {
  const { entity } = useHubs();
  const { data: rosterData } = useRoster();
  const { data: projects } = useProjects();
  const landedRef = useRef(false);

  useEffect(() => {
    if (landedRef.current) return;
    if (!rosterData || !projects) return;
    if (rosterData.promoted.length === 0) return;
    if (rosterData.streams.length > 0) {
      landedRef.current = true;
      return;
    }
    if (projects.length === 0) return;

    landedRef.current = true;
    const firstPromoted = rosterData.promoted[0];
    void entity
      .invoke<EventStream>("CreateStream", "First run", firstPromoted.instanceRef, projects[0].id)
      .then((stream) => openViewport(stream));
  }, [rosterData, projects, entity, openViewport]);

  return null;
}
