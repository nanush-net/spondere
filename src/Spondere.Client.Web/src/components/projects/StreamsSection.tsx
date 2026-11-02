import { useInstances } from '../../queries/useInstances';
import { groupBy } from '../../lib/groupBy';
import type { EventStream } from '../../types/wire';

interface StreamsSectionProps {
  streams: EventStream[];
  onOpenStream: (streamId: string) => void;
}

// The project's streams, grouped by the instance each one runs on. Click-through
// opens the stream viewport, the same door the roster opens.
//
// The grouping is the roster's own: one instance, many streams, and the instance
// is the agent-first label. Streams whose instance is gone still list, under a
// placeholder, so a broken reference is visible rather than hidden.
export function StreamsSection({ streams, onOpenStream }: StreamsSectionProps) {
  const { data: instances } = useInstances();

  if (streams.length === 0) {
    return <p className="project-section-empty">No streams in this project.</p>;
  }

  const nameByInstanceId = new Map(
    (instances ?? []).map((instance) => [instance.id, instance.name ?? 'Unnamed instance']),
  );
  const byInstance = groupBy(streams, (stream) => stream.instanceRef);

  return (
    <div className="project-streams">
      {[...byInstance.entries()].map(([instanceId, instanceStreams]) => (
        <div key={instanceId} className="project-stream-group">
          <div className="project-stream-group-name">
            {nameByInstanceId.get(instanceId) ?? 'Unknown instance'}
          </div>
          {instanceStreams.map((stream) => (
            <button
              key={stream.id}
              className="project-stream-row"
              onClick={() => onOpenStream(stream.id)}
            >
              {stream.name}
            </button>
          ))}
        </div>
      ))}
    </div>
  );
}
