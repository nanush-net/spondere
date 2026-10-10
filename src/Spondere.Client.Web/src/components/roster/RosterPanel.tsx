import { RosterInstanceRow } from './RosterInstanceRow';
import { useRoster } from '../../queries/useRoster';
import { groupBy } from '../../lib/groupBy';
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
    const streamsByInstanceRef = groupBy(
        data.streams.filter((stream) => stream.instanceRef !== null),
        (stream) => stream.instanceRef as string,
    );

    return (
        <div className="roster-panel">
            <div className="roster-panel-header">
                <span className="roster-panel-title">ROSTER</span>
            </div>
            <div className="roster-panel-body">
                {data.promoted.map((promoted) => (
                    <RosterInstanceRow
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