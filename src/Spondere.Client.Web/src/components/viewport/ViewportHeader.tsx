import type { EventStream, Promoted } from '../../types/wire';
import { useStreamName } from '../../queries/useStreamName';
import { EditableStreamName } from '../ui/EditableStreamName';

interface ViewportHeaderProps {
  stream: EventStream;
  promoted: Promoted;
  runStatus: string | null;
}

// Viewport header: the instance and stream context, each as an eyebrow over
// its name, followed by the stream's run status pill as a further block. The
// stream name is editable in place (D-UI-052) and reads the live name from the
// roster cache.
export function ViewportHeader({ stream, promoted, runStatus }: ViewportHeaderProps) {
  const streamName = useStreamName(stream.id, stream.name);

  return (
    <div className="viewport-header">
      <div className="viewport-header-field">
        <span className="viewport-header-eyebrow">INSTANCE</span>
        <span className="viewport-header-name">{promoted.display.name}</span>
      </div>
      <span className="viewport-header-divider" />
      <div className="viewport-header-field">
        <span className="viewport-header-eyebrow">STREAM NAME</span>
        <EditableStreamName
          streamId={stream.id}
          name={streamName}
          className="viewport-header-name"
        />
      </div>
      <span className="viewport-header-divider" />
      <span
        className={`status-pill status-pill--${(
          runStatus ?? 'idle'
        ).toLowerCase()}`}
      >
        {runStatus ?? 'Idle'}
      </span>
    </div>
  );
}
