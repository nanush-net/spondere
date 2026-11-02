import { Plus } from 'lucide-react';
import { useState } from 'react';
import { IconButton } from '../ui/IconButton';
import { InputModal } from '../ui/InputModal';
import { useQueryClient } from '@tanstack/react-query';
import { useHubs } from '../../connection/HubContext';
import { useProjects } from '../../queries/useProjects';
import { useRoster } from '../../queries/useRoster';
import { queryKeys } from '../../queries/keys';
import type { Project } from '../../types/wire';

interface ProjectsPaneProps {
  onOpenProject: (projectId: string, name: string) => void;
}

// The projects pane, sibling to the roster in the sidebar. The roster is
// navigation (agent-first); this is curation (project-first). Same objects, two
// doors.
//
// A row is a project's name and how many streams it holds. The count comes from
// the one roster query every surface already reads - grouping client-side beats
// a query per project.
//
// The default project is the one onboarding created, so it is the oldest; the
// pane pins it first and lists the rest by name.
export function ProjectsPane({ onOpenProject }: ProjectsPaneProps) {
  const { roster } = useHubs();
  const queryClient = useQueryClient();
  const { data: projects, isLoading, isError } = useProjects();
  const { data: rosterData } = useRoster();
  const [naming, setNaming] = useState(false);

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

  const streamCounts = new Map<string, number>();
  for (const stream of rosterData?.streams ?? []) {
    streamCounts.set(stream.projectRef, (streamCounts.get(stream.projectRef) ?? 0) + 1);
  }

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
    await roster.invoke<Project>('CreateProject', name);
    await queryClient.invalidateQueries({ queryKey: queryKeys.projects() });
  };

  return (
    <div className="projects-pane">
      <div className="projects-pane-header">
        <span className="projects-pane-title">Projects</span>
        <IconButton
          icon={Plus}
          tooltip="New project"
          size={20}
          iconSize={13}
          onClick={() => setNaming(true)}
        />
      </div>
      <div className="projects-pane-body">
        {ordered.map((project, index) => (
          <button
            key={project.id}
            className="projects-pane-row"
            onClick={() => onOpenProject(project.id, project.name)}
          >
            <span className="projects-pane-row-name">{project.name}</span>
            {index === 0 && <span className="projects-pane-row-pin">default</span>}
            <span className="projects-pane-row-count">{streamCounts.get(project.id) ?? 0}</span>
          </button>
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
