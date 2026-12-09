import type { EventStream } from '../../types/entities';
import { useInstance } from '../../queries/useInstance';
import { useProjects } from '../../queries/useProjects';
import { useStreamConfigIssues } from '../../queries/useStreamConfigIssues';
import { useHubs } from '../../connection/HubContext';
import { useStreamStatus, isHeldStatus } from '../../queries/useStreamStatus';
import { EditableName } from '../ui/EditableName';
import { Badge, type BadgeTone } from '../ui/Badge';
import { ConfigIssueBadge } from '../ui/ConfigIssueBadge';
import { RuntimeToggleButton } from '../ui/RuntimeToggleButton';
import { StaleRuntimeBadge } from './StaleRuntimeBadge';
import { StreamIdButton } from './StreamIdButton';

interface ViewportHeaderProps {
  stream: EventStream;
  runStatus: string | null;
}

// Viewport header: the "Stream" title, then the stream, instance, and project
// context, each as a label beside its name on one row, followed by the stream's
// run status pill as a further block. The stream name is editable in place; it
// is the roster's entry, which the rename push replaces.
export function ViewportHeader({ stream, runStatus }: ViewportHeaderProps) {
  const { entity } = useHubs();
  const { data: instance } = useInstance(stream.instanceRef ?? '');
  const { data: projects } = useProjects();
  const instanceName = instance?.name ?? 'Unnamed instance';
  // The project's name, read from the shared projects cache. The stream carries
  // only the reference, so a rename anywhere reaches every open viewport.
  const projectName = projects?.find((project) => project.id === stream.projectRef)?.name ?? 'Unknown project';
  // Structural validation of the stream's effective profile (base + overrides).
  // Warns when an override left the config invalid, mirroring the catalog's
  // instance-row indicator.
  const { data: configIssues } = useStreamConfigIssues(stream.id);
  // A pending gate hold outranks the run status in the pill: the run is
  // blocked on the user, not progressing.
  const held = isHeldStatus(useStreamStatus(stream.id));

  return (
    <div className="viewport-header">
      <span className="viewport-header-title">Stream</span>
      <span className="viewport-header-divider" />
      <div className="viewport-header-field">
        <span className="viewport-header-field-label">Stream Name:</span>
        <EditableName
          value={stream.name}
          onCommit={(next) => entity.invoke('RenameStream', stream.id, next)}
          className="viewport-header-name"
        />
      </div>
      <span className="viewport-header-divider" />
      <div className="viewport-header-field">
        <span className="viewport-header-field-label">Stream ID:</span>
        <StreamIdButton streamId={stream.id} />
      </div>
      <span className="viewport-header-divider" />
      <div className="viewport-header-field">
        <span className="viewport-header-field-label">Instance:</span>
        <span className="viewport-header-name">{instanceName}</span>
      </div>
      <span className="viewport-header-divider" />
      <div className="viewport-header-field">
        <span className="viewport-header-field-label">Project:</span>
        <span className="viewport-header-name">{projectName}</span>
      </div>
      <span className="viewport-header-divider" />
      <ConfigIssueBadge issues={configIssues ?? []} />
      <StaleRuntimeBadge streamId={stream.id} />
      <RuntimeToggleButton streamId={stream.id} />
      <Badge tone={held ? 'danger' : statusTone(runStatus)} shape="pill">
        {held ? 'Held' : runStatus ?? 'Idle'}
      </Badge>
    </div>
  );
}

// Run status -> badge tone. Running takes the primary accent; a completed run
// is neutral; aborted/failed take danger.
function statusTone(runStatus: string | null): BadgeTone {
  switch ((runStatus ?? 'idle').toLowerCase()) {
    case 'running':
      return 'primary';
    case 'aborted':
    case 'failed':
      return 'danger';
    default:
      return 'neutral';
  }
}
