import { CatalogInstanceCard } from './CatalogInstanceCard';
import type { EventStream, Instance, Promoted } from '../../types/entities';

export interface InstanceTableProps {
  // The instances the table shows, in display order.
  instances: Instance[];
  // Each instance's streams. An instance absent from the map has none.
  streamsByInstanceRef: Map<string, EventStream[]>;
  promotedByInstanceRef: Map<string, Promoted>;
  archetypeNameById: Map<string, string>;
  onOpenStream: (stream: EventStream) => void;
  onOpenConfig: (instanceId: string, archetypeId: string, title: string) => void;
  onOpenArchetype: (archetypeId: string) => void;
  highlightedInstanceId?: string | null;
  // Which row actions the table offers. The catalog shows all of them; a
  // project-scoped table shows the ones that navigate, because promoting and
  // archiving act on the whole installation rather than on what it is showing.
  actions?: InstanceTableActions;
  // Locks a new stream to one project. A project-scoped table sets it, so the
  // create action cannot file the stream outside the project being looked at.
  newStreamProjectId?: string;
}

export interface InstanceTableActions {
  promote: boolean;
  archive: boolean;
}

const ALL_ACTIONS: InstanceTableActions = { promote: true, archive: true };

// The instance table: column labels, then one card per instance, each expanding
// to the streams that run on it.
//
// The table is one component because two surfaces show the same thing - the
// catalog shows every instance, and a project shows the instances its streams
// run on. What differs between them is the rows they are given and which actions
// those rows offer, never the table's shape.
export function InstanceTable({
  instances,
  streamsByInstanceRef,
  promotedByInstanceRef,
  archetypeNameById,
  onOpenStream,
  onOpenConfig,
  onOpenArchetype,
  highlightedInstanceId = null,
  actions = ALL_ACTIONS,
  newStreamProjectId,
}: InstanceTableProps) {
  return (
    <section className="instance-section">
      <header className="instance-section-header">
        <span className="instance-section-title">Instances</span>
        <span className="instance-section-count">{instances.length}</span>
      </header>

      <div className="instance-table">
        {/* Column labels for the card grid. The caret column has no label
            worth printing. */}
        <div className="instance-table-head">
          <span />
          <span>Instance</span>
          <span>Description</span>
          <span>Archetype</span>
          <span>Visibility</span>
          <span />
        </div>

        <div className="instance-list">
          {instances.map((instance) => (
            <CatalogInstanceCard
              key={instance.id}
              instance={instance}
              promoted={promotedByInstanceRef.get(instance.id) ?? null}
              streams={streamsByInstanceRef.get(instance.id) ?? []}
              onOpenStream={onOpenStream}
              onOpenConfig={onOpenConfig}
              archetypeName={archetypeNameById.get(instance.archetypeRef)}
              onOpenArchetype={() => onOpenArchetype(instance.archetypeRef)}
              highlighted={highlightedInstanceId === instance.id}
              actions={actions}
              newStreamProjectId={newStreamProjectId}
            />
          ))}
        </div>
      </div>
    </section>
  );
}
