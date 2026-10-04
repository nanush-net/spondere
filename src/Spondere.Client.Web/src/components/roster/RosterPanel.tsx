import type { MockInstance } from '../../mock/data';
import { mockInstances } from '../../mock/data';
import { InstanceRow } from './InstanceRow';

interface RosterPanelProps {
  instances?: MockInstance[];
}

export function RosterPanel({ instances = mockInstances }: RosterPanelProps) {
  return (
    <div className="roster-panel">
      <div className="roster-panel-header">
        <span className="roster-panel-title">ROSTER</span>
      </div>
      <div className="roster-panel-body">
        {instances.map((instance) => (
          <InstanceRow key={instance.id} instance={instance} />
        ))}
      </div>
    </div>
  );
}