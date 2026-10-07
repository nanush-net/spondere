import { Layout, Actions, DockLocation, type Model } from 'flexlayout-react';
import { useState, useCallback, useRef } from 'react';
import { TooltipProvider } from '@radix-ui/react-tooltip';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { TopBar } from './TopBar';
import { IconBar } from './IconBar';
import { RosterPanel } from '../roster/RosterPanel';
import { StatusBar } from './StatusBar';
import { ViewportContent } from '../viewport/ViewportContent';
import { ViewportTabSync } from '../viewport/ViewportTabSync';
import { createOuterModel } from '../../layout/outerModel';
import { HubProvider } from '../../connection/HubContext';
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

  return (
    <QueryClientProvider client={queryClient}>
      <HubProvider queryClient={queryClient}>
        <TooltipProvider delayDuration={400}>
          <div className="app-shell">
            <TopBar />
            <div className="app-shell-middle">
              <IconBar
                activePanel={activePanel}
                onPanelChange={handlePanelChange}
                avatarInitials="MT"
              />
              <div className="app-shell-flexlayout">
                <Layout
                  model={model}
                  factory={(node) => {
                    const component = node.getComponent();

                    if (component === 'roster') {
                      return <RosterPanel onOpenStream={openViewport} />;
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