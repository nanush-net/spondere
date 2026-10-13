import { Layout, type ITabRenderValues, type TabNode } from 'flexlayout-react';
import { useMemo } from 'react';
import { createAdminModel } from '../../layout/adminModel';
import { renderTabIcon } from '../shell/tabIcons';
import { TabComponents } from '../../layout/tabComponents';
import { PoolManager } from './PoolManager';

// Admin viewport content (outer tab). No viewport-level header - the surface
// is an inner FlexLayout whose tabs the user can dock and organize, the same
// treatment as a stream viewport's panes. "Local Models" is the first tab.
export function AdminViewport() {
  const model = useMemo(() => createAdminModel(), []);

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

            if (component === TabComponents.adminModels) {
              return (
                <div className="admin-pane">
                  <PoolManager />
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
