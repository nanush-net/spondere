import { Layout, type ITabRenderValues, type TabNode } from 'flexlayout-react';
import { useMemo } from 'react';
import { createAdminModel } from '../../layout/adminModel';
import { renderTabIcon } from '../shell/tabIcons';

// Admin viewport content (outer tab). No viewport-level header - the surface
// is an inner FlexLayout whose tabs the user can dock and organize, the same
// treatment as a stream viewport's panes. The shell holds no admin surfaces
// yet; the empty-state copy stands in for the first one.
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
            return <div>Unknown component: {component}</div>;
          }}
        />
      </div>
    </div>
  );
}
