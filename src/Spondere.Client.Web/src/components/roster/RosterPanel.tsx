import { RosterInstanceRow } from './RosterInstanceRow';
import { StreamSortButtons } from '../ui/StreamSortButtons';
import { useNavigation } from '../shell/NavigationContext';
import { useRoster } from '../../queries/useRoster';
import { useStreamSort } from '../../store/streamSortStore';
import { groupBy } from '../../lib/groupBy';
import { sortStreams } from '../../lib/sortStreams';

// The roster: every promoted instance, with its streams nested under it.
//
// What a row can open comes from the shell's navigation, so this surface holds
// no callbacks of its own.
//
// The header carries the order controls. The preference is one, shared with the
// projects pane: the two panes list the same streams, so they never disagree
// about their order.
export function RosterPanel() {
    const { openStream, openConfig } = useNavigation();
    const { data, isLoading, isError } = useRoster();
    const { by, direction } = useStreamSort();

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

    // Order once, then group: a group keeps the order it reads, so every
    // instance's stream list comes out in the pane's chosen order.
    const orderedStreams = sortStreams(
        data.streams.filter((stream) => stream.instanceRef !== null),
        by,
        direction,
    );

    // Group streams under their promoted entry by instanceRef.
    const streamsByInstanceRef = groupBy(
        orderedStreams,
        (stream) => stream.instanceRef as string,
    );

    return (
        <div className="roster-panel">
            <div className="roster-panel-header">
                <span className="roster-panel-title">Roster</span>
                <div className="panel-header-actions">
                    <StreamSortButtons />
                </div>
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
