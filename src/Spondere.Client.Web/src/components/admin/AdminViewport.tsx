import { Layout, type ITabRenderValues, type TabNode } from 'flexlayout-react';
import { useMemo } from 'react';
import { createAdminModel } from '../../layout/adminModel';
import { TabComponents } from '../../layout/tabComponents';
import { renderTabIcon } from '../shell/tabIcons';
import { McpSection } from './McpSection';

// The admin viewport: a small header naming the surface, then the inner
// FlexLayout whose tabs the user can dock and organize, the same treatment as
// a stream viewport's panes.
export function AdminViewport() {
  const model = useMemo(() => createAdminModel(), []);

  return (
    <div className="viewport-content">
      <div className="viewport-header">
        <span className="viewport-header-title">Admin Panel</span>
      </div>
      <div className="viewport-flexlayout">
        <Layout
          model={model}
          onRenderTab={(node: TabNode, renderValues: ITabRenderValues) => {
            renderTabIcon(node, renderValues);
          }}
          factory={(node) => {
            const component = node.getComponent();
            if (component === TabComponents.mcp) return <McpSection />;
            return <div>Unknown component: {component}</div>;
          }}
        />
      </div>
    </div>
  );
}
