export function StatusBar() {
  return (
    <div className="status-bar">
      <div className="status-bar-left">
        <div className="status-bar-group">
          <div className="status-dot status-dot--idle" />
          <span className="status-bar-text">engine idle</span>
        </div>
        <div className="status-bar-group">
          <span className="status-bar-text">seq</span>
          <span className="status-bar-accent">0</span>
        </div>
      </div>
      <div className="status-bar-right">
        <div className="status-bar-group">
          <span className="status-bar-text">gates</span>
          <span className="status-bar-accent">auto</span>
        </div>
        <span className="status-bar-text">0.1.0</span>
      </div>
    </div>
  );
}