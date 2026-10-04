import type { MockStatusBar } from '../../mock/data';
import { mockStatusBar } from '../../mock/data';

interface StatusBarProps {
  data?: MockStatusBar;
}

export function StatusBar({ data = mockStatusBar }: StatusBarProps) {
  return (
    <div className="status-bar">
      <div className="status-bar-left">
        <div className="status-bar-group">
          <div className={`status-dot ${data.engineRunning ? 'status-dot--running' : 'status-dot--idle'}`} />
          <span className="status-bar-text">engine running</span>
        </div>
        <div className="status-bar-group">
          <span className="status-bar-text">seq</span>
          <span className="status-bar-accent">{data.globalSeqCount}</span>
        </div>
      </div>
      <div className="status-bar-right">
        <div className="status-bar-group">
          <span className="status-bar-text">gates</span>
          <span className="status-bar-accent">{data.hitlMode}</span>
        </div>
        <span className="status-bar-text">{data.version}</span>
      </div>
    </div>
  );
}