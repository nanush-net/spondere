import { useConnectionState } from '../../queries/useConnectionState';
import { useStreamStatuses, isActiveStatus } from '../../queries/useStreamStatus';
import { useRuntimeStreams } from '../../queries/useRuntimeStreams';

const APP_VERSION = '0.1.0';

// Status bar: browser-to-client connection (green/gray dot), engine run state
// with a running-stream count, and the app version. Connection and stream
// status come from the global (roster) scope.
export function StatusBar() {
  const connection = useConnectionState();
  const statuses = useStreamStatuses();
  // The always-mounted owner of the runtime snapshot, so every row's indicator
  // reads a cache the status bar keeps filled.
  useRuntimeStreams();

  const runningCount = Object.values(statuses).filter(isActiveStatus).length;
  const isConnected = connection === 'Connected';

  return (
    <div className="status-bar">
      <div className="status-bar-left">
        <div className="status-bar-group">
          <div
            className={`status-dot ${
              isConnected ? 'status-dot--running' : 'status-dot--idle'
            }`}
          />
          <span className="status-bar-text">
            {isConnected ? 'connected' : connection.toLowerCase()}
          </span>
        </div>
        <div className="status-bar-group">
          <span className="status-bar-text">Engine:</span>
          <span
            className={`status-bar-accent ${
              runningCount > 0 ? 'status-bar-accent--running' : ''
            }`}
          >
            {runningCount > 0 ? 'running' : 'idle'}
          </span>
          <span className="status-bar-text">|</span>
          <span className="status-bar-text">
            {runningCount} {runningCount === 1 ? 'stream' : 'streams'}
          </span>
        </div>
      </div>
      <div className="status-bar-right">
        <span className="status-bar-text">{APP_VERSION}</span>
      </div>
    </div>
  );
}
