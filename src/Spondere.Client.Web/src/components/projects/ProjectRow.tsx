import { useState, type MouseEvent } from 'react';
import { ChevronDown, ChevronRight, FolderOpen } from 'lucide-react';
import { IconButton } from '../ui/IconButton';
import { ProjectInstanceRow } from './ProjectInstanceRow';
import { groupBy } from '../../lib/groupBy';
import type { EventStream, Instance, Project } from '../../types/entities';

interface ProjectRowProps {
  project: Project;
  // The project's streams, already narrowed by the pane. They are what the row
  // holds, so they also decide which instances it lists.
  streams: EventStream[];
  instancesById: ReadonlyMap<string, Instance>;
  // The one project onboarding created, which the pane pins first.
  isDefault: boolean;
  onOpenProject: () => void;
  onOpenStream: (stream: EventStream) => void;
  onOpenConfig: (instanceId: string, archetypeId: string, title: string) => void;
}

// One project in the projects pane: caret + name + the count of streams it holds,
// expanding to the instances those streams run on, each of which expands to its
// streams. The same two-level fold the roster shows, read the other way round.
//
// The card is the whole click target, the same arrangement the roster's instance
// row uses: anywhere on it - the caret, the name, or the empty space between the
// name and the action - expands or collapses. Opening the project is the row's own
// action, because the click is already spoken for.
//
// The instances are the ones the project's streams run on, not every instance on
// the machine: a project reaches an instance only through a stream, so an instance
// with no stream here is not part of this project.
export function ProjectRow({
  project,
  streams,
  instancesById,
  isDefault,
  onOpenProject,
  onOpenStream,
  onOpenConfig,
}: ProjectRowProps) {
  const [expanded, setExpanded] = useState(false);

  const streamsByInstanceRef = groupBy(streams, (stream) => stream.instanceRef);

  // Children that own their own gesture opt out of the card's toggle.
  const stopToggle = (event: MouseEvent) => event.stopPropagation();

  return (
    <div className="instance-row">
      <div
        className="instance-row-card"
        onClick={() => setExpanded(!expanded)}
        role="button"
        tabIndex={0}
        aria-expanded={expanded}
        onKeyDown={(event) => {
          if (event.key === 'Enter' || event.key === ' ') {
            event.preventDefault();
            setExpanded(!expanded);
          }
        }}
      >
        <div className="instance-row-main">
          <span className="instance-row-caret" aria-hidden="true">
            {expanded ? <ChevronDown size={10} /> : <ChevronRight size={10} />}
          </span>
          <span className="instance-row-name">{project.name}</span>
          {isDefault && <span className="projects-pane-row-pin">default</span>}
          <span className="projects-pane-row-count">{streams.length}</span>
        </div>
        <div className="instance-row-actions" onClick={stopToggle}>
          <IconButton
            icon={FolderOpen}
            tooltip="Open project"
            size={20}
            iconSize={13}
            onClick={onOpenProject}
          />
        </div>
      </div>

      {expanded && (
        <div className="instance-row-streams">
          {streamsByInstanceRef.size === 0 && (
            <span className="projects-pane-empty">No streams in this project.</span>
          )}
          {[...streamsByInstanceRef.entries()].map(([instanceRef, instanceStreams]) => (
            <ProjectInstanceRow
              key={instanceRef}
              projectId={project.id}
              instance={instancesById.get(instanceRef)}
              streams={instanceStreams}
              onOpenStream={onOpenStream}
              onOpenConfig={onOpenConfig}
            />
          ))}
        </div>
      )}
    </div>
  );
}
