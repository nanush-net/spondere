import { useState } from 'react';
import { useQueryClient } from '@tanstack/react-query';
import { useHubs } from '../../connection/HubContext';
import { queryKeys } from '../../queries/keys';
import { useProject } from '../../queries/useProject';
import { useRoster } from '../../queries/useRoster';
import { usePathRules } from '../../queries/usePathRules';
import { useProjects } from '../../queries/useProjects';
import { CollapsibleSection } from '../ui/CollapsibleSection';
import { DirectivesSection } from './DirectivesSection';
import { FileAccessSection } from './FileAccessSection';
import { KnowledgeBasesSection } from './KnowledgeBasesSection';
import { MemorySection } from './MemorySection';
import { StreamsSection } from './StreamsSection';
import { Button } from '../ui/Button';
import { EditableName } from '../ui/EditableName';
import { Modal } from '../ui/Modal';
import type { ArchiveProjectResult } from '../../types/entities';

interface ProjectDetailProps {
  projectId: string;
}

// The project detail surface: the main-area curation surface for one project.
//
// Sections are folded by default with the fold always visible, so the surface
// reads as a list of folds. The roster stays navigation; this is where a
// project's standing data is curated. Same objects, two doors.
export function ProjectDetail({ projectId }: ProjectDetailProps) {
  const { entity } = useHubs();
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
    await entity.invoke('RenameProject', project.id, name);
    await queryClient.invalidateQueries({ queryKey: queryKeys.projects() });
  };

  const handleArchive = async () => {
    setConfirmArchive(false);
    const result = await entity.invoke<ArchiveProjectResult>('ArchiveProject', project.id);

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
      {/* The same header anatomy the stream and instance config viewports use: the
          surface's name at the left, then the context it is showing as an eyebrow
          over its name. A project's one context is the project itself. */}
      <div className="viewport-header">
        <span className="viewport-header-title">Project</span>
        <span className="viewport-header-divider" />
        <div className="viewport-header-field">
          <span className="viewport-header-eyebrow">Project Name</span>
          <EditableName
            value={project.name}
            onCommit={(next) => void rename(next)}
            className="viewport-header-name"
            tooltip="Double-click to rename"
          />
        </div>
        {isDefault && <span className="project-detail-pin">default</span>}
        <span className="viewport-header-divider" />
        <Button
          variant="ghost"
          size="s"
          tone="danger"
          className="project-detail-archive"
          onClick={() => setConfirmArchive(true)}
        >
          Archive
        </Button>
      </div>

      <div className="project-detail-body">
        <FileAccessSection projectId={project.id} rules={rules ?? []} />

        <DirectivesSection project={project} />

        <CollapsibleSection title="Memory" defaultOpen={false}>
          <MemorySection project={project} />
        </CollapsibleSection>

        <CollapsibleSection title="Knowledge base" defaultOpen={false}>
          <KnowledgeBasesSection project={project} />
        </CollapsibleSection>

        <CollapsibleSection title="Streams" defaultOpen={false}>
          <StreamsSection projectId={project.id} streams={projectStreams} />
        </CollapsibleSection>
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
