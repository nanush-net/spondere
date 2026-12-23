import { Layout, Actions, TabNode, type Model, type ITabRenderValues } from 'flexlayout-react';
import { RosterPanel } from '../roster/RosterPanel';
import { ProjectsPane } from '../projects/ProjectsPane';
import { ProjectDetail } from '../projects/ProjectDetail';
import { ViewportContent } from '../viewport/ViewportContent';
import { InstanceConfigPage } from '../config/InstanceConfigPage';
import { ConfigUnsavedDot, ArchetypeUnsavedDot } from '../ui/UnsavedDot';
import { UnreadDot } from '../ui/UnreadDot';
import { AdminViewport } from '../admin/AdminViewport';
import { UserViewport } from '../user/UserViewport';
import { McpViewport } from '../mcp/McpViewport';
import { ArchetypesViewport } from '../catalog/ArchetypesViewport';
import { InstancesViewport } from '../catalog/InstancesViewport';
import { PoolsViewport } from '../catalog/PoolsViewport';
import { ArchetypeEditorViewport } from '../canvas/ArchetypeEditorViewport';
import { renderTabIcon } from './tabIcons';
import { TabComponents } from '../../layout/tabComponents';
import { scopeKey } from '../../lib/scopeKey';
import { useAuthStore } from '../../store/authStore';

interface OuterLayoutProps {
  model: Model;
  // Filled by the close guard; every tab close routes through it.
  closeRequestRef: { current: ((tabId: string) => void) | null };
  onModelChange: () => void;
}

// The outer FlexLayout surface: one tab per open viewport, plus the roster
// border. It renders the tabs and nothing else - the model it draws belongs to
// the shell that owns it.
//
// What each tab can open is not a layout concern, so no tab surface receives a
// navigation callback from here: every one of them reads the shell's navigation
// from context. The factory decides which surface a tab is, and nothing more.
export function OuterLayout({ model, closeRequestRef, onModelChange }: OuterLayoutProps) {
  // Cosmetic only: the server enforces the admin role on every admin route.
  // This only keeps the surface from rendering for a non-admin session.
  const role = useAuthStore((s) => s.role);

  return (
    <Layout
      model={model}
      onAction={(action) => {
        // Every tab close routes through the one guard: halt the action here,
        // the guard closes (or prompts) instead.
        if (action.type === Actions.DELETE_TAB) {
          closeRequestRef.current?.(action.data.node);
          return undefined;
        }
        return action;
      }}
      onModelChange={onModelChange}
      onRenderTab={(node: TabNode, renderValues: ITabRenderValues) => {
        renderTabIcon(node, renderValues);

        // Unsaved-changes indicator on the config viewport tab. The dot
        // subscribes to the store itself, so it updates without re-rendering
        // the layout.
        const config = node.getConfig();
        if (node.getComponent() === TabComponents.config && config?.instanceId) {
          renderValues.buttons.push(
            <ConfigUnsavedDot key="unsaved" scopeKey={scopeKey('instance', config.instanceId)} />,
          );
        }

        // Unsaved-changes indicator on the archetype editor tab - the same dot,
        // reading the editor document's dirty flag.
        if (node.getComponent() === TabComponents.archetypeEditor && config?.archetypeId) {
          renderValues.buttons.push(
            <ArchetypeUnsavedDot key="unsaved" editorKey={config.archetypeId} />,
          );
        }

        // Unread indicator on a stream viewport tab: shown while the stream
        // holds a finished run the user has not looked at.
        if (node.getComponent() === TabComponents.viewport && config?.streamId) {
          renderValues.buttons.push(
            <UnreadDot key="unread" streamId={config.streamId} />,
          );
        }
      }}
      onAuxMouseClick={(node, event) => {
        // Middle-click closes a viewport tab (the same as the X). Only the outer
        // layout wires this - pane tabs inside a stream viewport are untouched.
        // Non-closeable tabs (the roster border) are skipped.
        if (event.button !== 1) return;
        if (node instanceof TabNode && node.isCloseable()) {
          closeRequestRef.current?.(node.getId());
        }
      }}
      factory={(node) => {
        const component = node.getComponent();
        const config = node.getConfig();

        if (component === TabComponents.roster) {
          return <RosterPanel />;
        }

        if (component === TabComponents.projects) {
          return <ProjectsPane />;
        }

        if (component === TabComponents.projectDetail && config?.projectId) {
          return <ProjectDetail projectId={config.projectId} />;
        }

        if (component === TabComponents.viewport && config?.streamId) {
          return <ViewportContent streamId={config.streamId} />;
        }

        if (component === TabComponents.config && config?.instanceId && config?.archetypeId) {
          return (
            <InstanceConfigPage
              instanceId={config.instanceId}
              archetypeId={config.archetypeId}
              title={config.title}
            />
          );
        }

        if (component === TabComponents.mcp) {
          return <McpViewport />;
        }

        if (component === TabComponents.admin) {
          return role === 'admin' ? <AdminViewport /> : <div className="viewport-content" />;
        }

        if (component === TabComponents.user) {
          return <UserViewport />;
        }

        if (component === TabComponents.catalogArchetypes) {
          return <ArchetypesViewport />;
        }

        if (component === TabComponents.catalogInstances) {
          return <InstancesViewport />;
        }

        if (component === TabComponents.catalogPools) {
          return <PoolsViewport />;
        }

        if (component === TabComponents.archetypeEditor && config?.archetypeId) {
          return <ArchetypeEditorViewport archetypeId={config.archetypeId} />;
        }

        return <div>Unknown component: {component}</div>;
      }}
    />
  );
}
