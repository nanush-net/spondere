import type { EventStream, Promoted } from '../../types/wire';
import { useStreamName } from '../../queries/useStreamName';
import { useInstance } from '../../queries/useInstance';
import { useStreamConfigIssues } from '../../queries/useStreamConfigIssues';
import { useHubs } from '../../connection/HubContext';
import { EditableName } from '../ui/EditableName';
import { Badge, type BadgeTone } from '../ui/Badge';
import { ConfigIssueBadge } from '../ui/ConfigIssueBadge';
import { RuntimeToggleButton } from '../ui/RuntimeToggleButton';

interface ViewportHeaderProps {
  stream: EventStream;
  promoted: Promoted;
  runStatus: string | null;
}

// Viewport header: the "Stream" title, then the stream and instance context,
// each as an eyebrow over its name, followed by the stream's run status pill as
// a further block. The stream name is editable in place and reads
// the live name from the roster cache.
export function ViewportHeader({ stream, promoted, runStatus }: ViewportHeaderProps) {
  const { roster } = useHubs();
  const streamName = useStreamName(stream.id, stream.name);
  const { data: instance } = useInstance(promoted.instanceRef);
  const instanceName = instance?.name ?? 'Unnamed instance';
  // Structural validation of the stream's effective profile (base + overrides).
  // Warns when an override left the config invalid, mirroring the catalog's
  // instance-row indicator.
  const { data: configIssues } = useStreamConfigIssues(stream.id);

  return (
    <div className="viewport-header">
      <span className="viewport-header-title">Stream</span>
      <span className="viewport-header-divider" />
      <div className="viewport-header-field">
        <span className="viewport-header-eyebrow">Stream Name</span>
        <EditableName
          value={streamName}
          onCommit={(next) => roster.invoke('RenameStream', stream.id, next)}
          className="viewport-header-name"
        />
      </div>
      <span className="viewport-header-divider" />
      <div className="viewport-header-field">
        <span className="viewport-header-eyebrow">Instance</span>
        <span className="viewport-header-name">{instanceName}</span>
      </div>
      <span className="viewport-header-divider" />
      <ConfigIssueBadge issues={configIssues ?? []} />
      <RuntimeToggleButton streamId={stream.id} />
      <Badge tone={statusTone(runStatus)} shape="pill">
        {runStatus ?? 'Idle'}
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
