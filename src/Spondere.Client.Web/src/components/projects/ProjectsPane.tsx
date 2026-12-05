import { Plus } from 'lucide-react';
import { useState } from 'react';
import { IconButton } from '../ui/IconButton';
import { InputModal } from '../ui/InputModal';
import { useQueryClient } from '@tanstack/react-query';
import { useHubs } from '../../connection/HubContext';
import { useProjects } from '../../queries/useProjects';
import { useInstances } from '../../queries/useInstances';
import { useRoster } from '../../queries/useRoster';
import { queryKeys } from '../../queries/keys';
import { useNavigation } from '../shell/NavigationContext';
import { ProjectRow } from './ProjectRow';
import { StreamSortButtons } from '../ui/StreamSortButtons';
import { useStreamSort } from '../../store/streamSortStore';
import { groupBy } from '../../lib/groupBy';
import { sortStreams } from '../../lib/sortStreams';
import type { Project } from '../../types/entities';

// The projects pane, sibling to the roster in the sidebar. The roster is
// navigation (agent-first); this is curation (project-first). Same objects, two
// doors.
//
// A project folds open onto the instances its streams run on, and an instance
// folds open onto its streams here. That is the roster's two-level fold read from
// the project side: the roster answers "what is running", this answers "what does
// this project hold".
//
// The counts and the grouping come from the one roster query every surface already
// reads - grouping client-side beats a query per project.
//
// The default project is the one the first sign-in created, so it is the oldest;
// the pane pins it first and lists the rest by name.
export function ProjectsPane() {
  const { openProject, openStream, openConfig } = useNavigation();
  const { entity } = useHubs();
  const queryClient = useQueryClient();
  const { data: projects, isLoading, isError } = useProjects();
  const { data: instances } = useInstances();
  const { data: rosterData } = useRoster();
  const [naming, setNaming] = useState(false);
  const { by, direction } = useStreamSort();

  if (isLoading || isError || !projects) {
    return (
      <div className="projects-pane">
        <div className="projects-pane-header">
          <span className="projects-pane-title">Projects</span>
        </div>
        {isError && (
          <div className="projects-pane-body">
            <span className="projects-pane-error">Failed to load projects</span>
          </div>
        )}
      </div>
    );
  }

  // Order once, then group: ProjectRow groups by instance on the order it reads,
  // so each instance's stream list comes out in the pane's chosen order.
  const orderedStreams = sortStreams(rosterData?.streams ?? [], by, direction);
  const streamsByProjectRef = groupBy(orderedStreams, (stream) => stream.projectRef);
  const instancesById = new Map((instances ?? []).map((instance) => [instance.id, instance]));

  // The default project is pinned first: it is the one that existed before the
  // user made any, which is the only thing that makes it the default.
  const defaultProject = projects[0];
  const ordered = [
    ...(defaultProject ? [defaultProject] : []),
    ...projects.slice(1).sort((left, right) => left.name.localeCompare(right.name)),
  ];

  // A created project is pushed to every browser as a projects-cache
  // invalidation, and this pane refreshes its own list off the same call, so the
  // new row is there whether or not the push has landed yet.
  const handleCreate = async (name: string) => {
    setNaming(false);
    await entity.invoke<Project>('CreateProject', name);
    await queryClient.invalidateQueries({ queryKey: queryKeys.projects() });
  };

  return (
    <div className="projects-pane">
      <div className="projects-pane-header">
        <span className="projects-pane-title">Projects</span>
        <div className="panel-header-actions">
          <StreamSortButtons />
          <IconButton
            icon={Plus}
            tooltip="New project"
            size={20}
            iconSize={13}
            onClick={() => setNaming(true)}
          />
        </div>
      </div>
      <div className="projects-pane-body">
        {ordered.map((project, index) => (
          <ProjectRow
            key={project.id}
            project={project}
            streams={streamsByProjectRef.get(project.id) ?? []}
            instancesById={instancesById}
            isDefault={index === 0}
            onOpenProject={() => openProject(project.id, project.name)}
            onOpenStream={openStream}
            onOpenConfig={openConfig}
          />
        ))}
      </div>

      <InputModal
        open={naming}
        onClose={() => setNaming(false)}
        title="New project"
        label="Project name"
        submitLabel="Create"
        onSubmit={(name) => void handleCreate(name)}
      />
    </div>
  );
}
