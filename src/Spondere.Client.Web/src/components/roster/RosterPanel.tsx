import { RosterInstanceRow } from './RosterInstanceRow';
import { useNavigation } from '../shell/NavigationContext';
import { useRoster } from '../../queries/useRoster';
import { groupBy } from '../../lib/groupBy';

// The roster: every promoted instance, with its streams nested under it.
//
// What a row can open comes from the shell's navigation, so this surface holds
// no callbacks of its own.
export function RosterPanel() {
    const { openStream, openConfig } = useNavigation();
    const { data, isLoading, isError } = useRoster();

    if (isLoading || isError || !data) {
        return (
            <div className="roster-panel">
                <div className="roster-panel-header">
                    <span className="roster-panel-title">Roster</span>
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
                <span className="roster-panel-title">Roster</span>
            </div>
            <div className="roster-panel-body">
                {data.promoted.map((promoted) => (
                    <RosterInstanceRow
                        key={promoted.id}
                        promoted={promoted}
                        streams={streamsByInstanceRef.get(promoted.instanceRef) ?? []}
                        onOpenStream={openStream}
                        onOpenConfig={openConfig}
                    />
                ))}
            </div>
        </div>
    );
}
