import { useConnectionState } from '../../queries/useConnectionState';
import { useStreamStatuses, isActiveStatus } from '../../queries/useStreamStatus';
import { useRuntimeStreams, useStaleStreams } from '../../queries/useRuntimeStreams';
import { Badge, type BadgeTone } from '../ui/Badge';
import type { ConnectionState } from '../../types/connection';

// Status bar: the server link state, the engine run state with a running-stream
// count, and the app version. Both states come from the global (roster) scope.
// Each is a labelled badge carrying a word - a state the user has to decode from
// a colour is a state they cannot read, and a badge with no label makes them
// guess what it describes.
//
// The version is the client process's own build version, handed down from the
// auth gate: it arrives with the status response the gate fetches on every load,
// so it names the build that is serving this page rather than a number written
// into the bundle.
export function StatusBar({ appVersion }: { appVersion: string }) {
  const connection = useConnectionState();
  const statuses = useStreamStatuses();
  // The always-mounted owner of the runtime snapshot and the stale-runtime
  // snapshot, so every row's indicator reads a cache the status bar keeps filled.
  useRuntimeStreams();
  useStaleStreams();

  const runningCount = Object.values(statuses).filter(isActiveStatus).length;
  const engineRunning = runningCount > 0;

  return (
    <div className="status-bar">
      <div className="status-bar-left">
        <div className="status-bar-group">
          <span className="status-bar-text">Server:</span>
          <Badge tone={connectionTone(connection)} shape="pill">
            {connection}
          </Badge>
        </div>
        <span className="status-bar-text">|</span>
        <div className="status-bar-group">
          <span className="status-bar-text">Engine:</span>
          <Badge tone={engineRunning ? 'primary' : 'neutral'} shape="pill">
            {engineRunning ? 'Running' : 'Idle'}
          </Badge>
          <span className="status-bar-text">
            {runningCount} {runningCount === 1 ? 'stream' : 'streams'}
          </span>
        </div>
      </div>
      <div className="status-bar-right">
        <span className="status-bar-text">{appVersion}</span>
      </div>
    </div>
  );
}

// Connection state -> badge tone. Connected is the primary accent; a link that
// is coming back up is cautionary; a broken link is danger.
function connectionTone(connection: ConnectionState): BadgeTone {
  switch (connection) {
    case 'Connected':
      return 'primary';
    case 'Reconnecting':
      return 'warning';
    case 'Disconnected':
      return 'danger';
    default:
      return 'neutral';
  }
}
