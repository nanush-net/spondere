import { Layout, Actions } from 'flexlayout-react';
import { useState, useCallback } from 'react';
import { TooltipProvider } from '@radix-ui/react-tooltip';
import type { Model } from 'flexlayout-react';
import { TopBar } from './TopBar';
import { IconBar } from './IconBar';
import { RosterPanel } from '../roster/RosterPanel';
import { StatusBar } from './StatusBar';
import { ViewportContent } from '../viewport/ViewportContent';
import { createOuterModel } from '../../layout/outerModel';
import { mockViewports, mockAvatar } from '../../mock/data';
import '../../styles/global.css';

export function App() {
  const [activePanel, setActivePanel] = useState('roster');
  const [model] = useState<Model>(() => createOuterModel());

  const handlePanelChange = useCallback((panel: string) => {
    setActivePanel(panel);
    if (panel === 'roster') {
      model.doAction(Actions.selectTab('roster-tab'));
    }
  }, [model]);

  return (
    <TooltipProvider delayDuration={400}>
      <div className="app-shell">
        <TopBar />
        <div className="app-shell-middle">
          <IconBar
            activePanel={activePanel}
            onPanelChange={handlePanelChange}
            avatarInitials={mockAvatar.initials}
          />
          <div className="app-shell-flexlayout">
            <Layout
              model={model}
              factory={(node) => {
                const component = node.getComponent();

                if (component === 'roster') {
                  return <RosterPanel />;
                }

                if (component === 'viewport') {
                  const viewport = mockViewports.find((vp) => vp.id === node.getId());
                  if (viewport) {
                    return <ViewportContent viewport={viewport} />;
                  }
                }

                return <div>Unknown component: {component}</div>;
              }}
            />
          </div>
        </div>
        <StatusBar />
      </div>
    </TooltipProvider>
  );
}
