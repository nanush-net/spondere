import { InstanceRow } from './InstanceRow';
import { useRoster } from '../../queries/useRoster';
import type { EventStream, Promoted } from '../../types/wire';

interface RosterPanelProps {
  onOpenStream: (stream: EventStream, promoted: Promoted) => void;
  onOpenConfig: (instanceId: string, archetypeId: string, title: string) => void;
}

export function RosterPanel({ onOpenStream, onOpenConfig }: RosterPanelProps) {
    const { data, isLoading, isError } = useRoster();

    if (isLoading || isError || !data) {
        return (
            <div className="roster-panel">
                <div className="roster-panel-header">
                    <span className="roster-panel-title">ROSTER</span>
                </div>
                {isError && (
                    <div className="roster-panel-body">
                        <span className="roster-panel-error">Failed to load roster</span>
                    </div>
                )}
            </div>
        );
    }

    // Group streams under their promoted entry by instanceRef.
    const streamsByInstanceRef = new Map<string, EventStream[]>();
    for (const stream of data.streams) {
        if (stream.instanceRef === null) continue;
        const existing = streamsByInstanceRef.get(stream.instanceRef);
        if (existing) {
            existing.push(stream);
        } else {
            streamsByInstanceRef.set(stream.instanceRef, [stream]);
        }
    }

    return (
        <div className="roster-panel">
            <div className="roster-panel-header">
                <span className="roster-panel-title">ROSTER</span>
            </div>
            <div className="roster-panel-body">
                {data.promoted.map((promoted) => (
                    <InstanceRow
                        key={promoted.id}
                        promoted={promoted}
                        streams={streamsByInstanceRef.get(promoted.instanceRef) ?? []}
                        onOpenStream={onOpenStream}
                        onOpenConfig={onOpenConfig}
                    />
                ))}
            </div>
        </div>
    );
}