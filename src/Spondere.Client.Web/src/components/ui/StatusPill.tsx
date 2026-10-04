import type { StreamStatus } from '../../mock/data';
import { streamStatusColors, streamStatusLabels } from '../../mock/data';

interface StatusPillProps {
  status: StreamStatus;
}

export function StatusPill({ status }: StatusPillProps) {
  const color = streamStatusColors[status];
  const label = streamStatusLabels[status];

  return (
    <span
      className="status-pill"
      style={{
        borderColor: color,
        color: color,
      }}
    >
      <span className="status-dot" style={{ background: color }} />
      {label}
    </span>
  );
}