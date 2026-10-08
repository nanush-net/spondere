import { Layout, type ITabRenderValues, type TabNode } from 'flexlayout-react';
import { useMemo } from 'react';
import { createAdminModel } from '../../layout/adminModel';
import { TAB_ICONS } from '../shell/tabIcons';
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
            const Icon = TAB_ICONS[node.getComponent() ?? ''];
            if (Icon) renderValues.leading = <Icon size={12} />;
          }}
          factory={(node) => {
            const component = node.getComponent();

            if (component === 'admin-models') {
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
