import { useState } from 'react';
import { useQueryClient } from '@tanstack/react-query';
import { useHubs } from '../../connection/HubContext';
import { queryKeys } from '../../queries/keys';
import { useProject } from '../../queries/useProject';
import { useRoster } from '../../queries/useRoster';
import { usePathRules } from '../../queries/usePathRules';
import { useProjects } from '../../queries/useProjects';
import { ProjectSection } from './ProjectSection';
import { DirectivesSection } from './DirectivesSection';
import { FileAccessSection } from './FileAccessSection';
import { KnowledgeBasesSection } from './KnowledgeBasesSection';
import { MemorySection } from './MemorySection';
import { StreamsSection } from './StreamsSection';
import { Button } from '../ui/Button';
import { EditableName } from '../ui/EditableName';
import { Modal } from '../ui/Modal';
import type { ArchiveProjectResult } from '../../types/wire';

interface ProjectDetailProps {
  projectId: string;
  onOpenStream: (streamId: string) => void;
}

// The project detail surface: the main-area curation surface for one project.
//
// Sections are folded by default with the fold always visible, so the surface
// reads as a list of folds. The roster stays navigation; this is where a
// project's standing data is curated. Same objects, two doors.
export function ProjectDetail({ projectId, onOpenStream }: ProjectDetailProps) {
  const { roster } = useHubs();
  const queryClient = useQueryClient();
  const { data: project, isError } = useProject(projectId);
  const { data: projects } = useProjects();
  const { data: rosterData } = useRoster();
  const { data: rules } = usePathRules(projectId);

  const [confirmArchive, setConfirmArchive] = useState(false);
  const [archiveRefusal, setArchiveRefusal] = useState<string[] | null>(null);

  if (isError) {
    return <div className="project-detail project-detail--error">Failed to load project</div>;
  }

  if (!project) return null;

  const projectStreams = (rosterData?.streams ?? []).filter(
    (stream) => stream.projectRef === project.id,
  );

  const isDefault = projects?.[0]?.id === project.id;

  // A rename is not pushed: the surface that made it refreshes the caches it
  // reads. The projects list carries the name, so it is invalidated with the one
  // project entry.
  const rename = async (name: string) => {
    await roster.invoke('RenameProject', project.id, name);
    await queryClient.invalidateQueries({ queryKey: queryKeys.projects() });
  };

  const handleArchive = async () => {
    setConfirmArchive(false);
    const result = await roster.invoke<ArchiveProjectResult>('ArchiveProject', project.id);

    if (result.status === 'Blocked') {
      setArchiveRefusal(result.runningStreamNames);
      return;
    }

    // The project leaves the list and its detail tab is pruned with it. Both read
    // the projects query, so one invalidation covers them.
    await queryClient.invalidateQueries({ queryKey: queryKeys.projects() });
    await queryClient.invalidateQueries({ queryKey: queryKeys.roster() });
  };

  return (
    <div className="project-detail">
      <div className="project-detail-header">
        <div className="project-detail-heading">
          <EditableName
            value={project.name}
            onCommit={(next) => void rename(next)}
            className="project-detail-name"
          />
          {isDefault && <span className="project-detail-pin">default</span>}
        </div>
        <Button variant="ghost" size="s" tone="danger" onClick={() => setConfirmArchive(true)}>
          Archive
        </Button>
      </div>

      <div className="project-detail-body">
        <ProjectSection title="File Access">
          <FileAccessSection projectId={project.id} rules={rules ?? []} />
        </ProjectSection>

        <ProjectSection title="Directives">
          <DirectivesSection project={project} />
        </ProjectSection>

        <ProjectSection title="Memory">
          <MemorySection project={project} />
        </ProjectSection>

        <ProjectSection title="Knowledge Bases">
          <KnowledgeBasesSection project={project} />
        </ProjectSection>

        <ProjectSection title="Streams">
          <StreamsSection streams={projectStreams} onOpenStream={onOpenStream} />
        </ProjectSection>
      </div>

      <Modal
        open={confirmArchive}
        onClose={() => setConfirmArchive(false)}
        title="Archive project"
        message={`Archive "${project.name}"? Its ${projectStreams.length} stream(s) and their event tapes are archived with it. Nothing is deleted: the data moves to the archive folder.`}
        buttons={[
          { label: 'Cancel', onClick: () => setConfirmArchive(false) },
          { label: 'Archive', tone: 'danger', onClick: () => void handleArchive() },
        ]}
      />

      <Modal
        open={archiveRefusal !== null}
        onClose={() => setArchiveRefusal(null)}
        title="Cannot archive while a run is in flight"
        message={`These streams are running: ${(archiveRefusal ?? []).join(', ')}. Stop their runs first, then archive the project.`}
        buttons={[{ label: 'Close', onClick: () => setArchiveRefusal(null) }]}
      />
    </div>
  );
}
