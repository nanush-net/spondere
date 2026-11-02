import { Layout, Actions, TabNode, type Model, type ITabRenderValues } from 'flexlayout-react';
import { RosterPanel } from '../roster/RosterPanel';
import { ProjectsPane } from '../projects/ProjectsPane';
import { ProjectDetail } from '../projects/ProjectDetail';
import { ViewportContent } from '../viewport/ViewportContent';
import { InstanceConfigPage } from '../config/InstanceConfigPage';
import { ConfigUnsavedDot, ArchetypeUnsavedDot } from '../ui/UnsavedDot';
import { AdminViewport } from '../admin/AdminViewport';
import { ArchetypesViewport } from '../catalog/ArchetypesViewport';
import { InstancesViewport } from '../catalog/InstancesViewport';
import { PoolsViewport } from '../catalog/PoolsViewport';
import { ArchetypeEditorViewport } from '../canvas/ArchetypeEditorViewport';
import { renderTabIcon } from './tabIcons';
import { TabComponents } from '../../layout/tabComponents';
import { scopeKey } from '../../lib/scopeKey';
import type { EventStream } from '../../types/wire';

interface OuterLayoutProps {
  model: Model;
  // Filled by the close guard; every tab close routes through it.
  closeRequestRef: { current: ((tabId: string) => void) | null };
  onModelChange: () => void;
  onOpenStream: (stream: EventStream) => void;
  // Opens a stream's viewport from its id alone, as the project detail does: the
  // surface holds a reference, not the entity.
  onOpenStreamById: (streamId: string) => void;
  onOpenProject: (projectId: string, name: string) => void;
  onOpenConfig: (instanceId: string, archetypeId: string, title: string) => void;
  onOpenArchetypeEditor: (archetypeId: string, name: string) => void;
  onShowArchetype: (archetypeId: string) => void;
  onShowInstancesOfArchetype: (archetypeId: string) => void;
}

// The outer FlexLayout surface: one tab per open viewport, plus the roster
// border. It renders the tabs and nothing else - the model it draws, and every
// action that opens a tab, belong to the shell that owns them.
export function OuterLayout({
  model,
  closeRequestRef,
  onModelChange,
  onOpenStream,
  onOpenStreamById,
  onOpenProject,
  onOpenConfig,
  onOpenArchetypeEditor,
  onShowArchetype,
  onShowInstancesOfArchetype,
}: OuterLayoutProps) {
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

        if (component === TabComponents.roster) {
          return <RosterPanel onOpenStream={onOpenStream} onOpenConfig={onOpenConfig} />;
        }

        if (component === TabComponents.projects) {
          return <ProjectsPane onOpenProject={onOpenProject} />;
        }

        if (component === TabComponents.projectDetail) {
          const config = node.getConfig();
          if (config?.projectId) {
            return (
              <ProjectDetail
                projectId={config.projectId}
                onOpenStream={(streamId) => onOpenStreamById(streamId)}
              />
            );
          }
        }

        if (component === TabComponents.viewport) {
          const config = node.getConfig();
          if (config?.streamId) {
            return <ViewportContent streamId={config.streamId} />;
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
                onOpenArchetype={onOpenArchetypeEditor}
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
              onShowInstancesOfArchetype={onShowInstancesOfArchetype}
              onOpenArchetypeEditor={onOpenArchetypeEditor}
            />
          );
        }

        if (component === TabComponents.catalogInstances) {
          return (
            <InstancesViewport
              onOpenStream={onOpenStream}
              onOpenConfig={onOpenConfig}
              onOpenArchetype={onShowArchetype}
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
                onOpenEditor={onOpenArchetypeEditor}
              />
            );
          }
        }

        return <div>Unknown component: {component}</div>;
      }}
    />
  );
}
