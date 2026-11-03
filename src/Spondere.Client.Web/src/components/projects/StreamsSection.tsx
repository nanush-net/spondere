import { useInstances } from '../../queries/useInstances';
import { useRoster } from '../../queries/useRoster';
import { useArchetypes } from '../../queries/useArchetypes';
import { useNavigation } from '../shell/NavigationContext';
import { InstanceTable } from '../catalog/InstanceTable';
import { groupBy } from '../../lib/groupBy';
import type { EventStream, Instance, Promoted } from '../../types/entities';

interface StreamsSectionProps {
  projectId: string;
  streams: EventStream[];
}

// The project's streams, shown as the catalog's instance table scoped to this
// project: one card per instance the project's streams run on, each expanding to
// its streams here.
//
// It is the same table the catalog renders, fed a narrower list. The row actions
// that act on the whole installation - promote and archive - are left out,
// because a project surface is showing one slice of the work and those actions
// reach past it. Everything else, including creating a stream, stays, and a
// stream created here lands in this project.
export function StreamsSection({ projectId, streams }: StreamsSectionProps) {
  const { openStream, openConfig, showArchetype } = useNavigation();
  const { data: instances } = useInstances();
  const { data: rosterData } = useRoster();
  const { data: archetypes } = useArchetypes();

  if (streams.length === 0) {
    return <p className="project-section-empty">No streams in this project.</p>;
  }

  const archetypeNameById = new Map<string, string>();
  for (const archetype of archetypes ?? []) {
    archetypeNameById.set(archetype.id, archetype.name ?? archetype.id.slice(0, 8));
  }

  const promotedByInstanceRef = new Map<string, Promoted>();
  for (const promoted of rosterData?.promoted ?? []) {
    promotedByInstanceRef.set(promoted.instanceRef, promoted);
  }

  const streamsByInstanceRef = groupBy(streams, (stream) => stream.instanceRef);

  // Only the instances this project's streams run on. An instance that has been
  // archived is not in the list, so its streams drop out with it: the card would
  // have nothing to name it by.
  const instanceById = new Map((instances ?? []).map((instance) => [instance.id, instance]));
  const projectInstances: Instance[] = [...streamsByInstanceRef.keys()]
    .map((instanceRef) => instanceById.get(instanceRef))
    .filter((instance): instance is Instance => instance !== undefined);

  if (projectInstances.length === 0) {
    return <p className="project-section-empty">No streams in this project.</p>;
  }

  return (
    <div className="project-streams">
      <InstanceTable
        instances={projectInstances}
        streamsByInstanceRef={streamsByInstanceRef}
        promotedByInstanceRef={promotedByInstanceRef}
        archetypeNameById={archetypeNameById}
        onOpenStream={openStream}
        onOpenConfig={openConfig}
        onOpenArchetype={showArchetype}
        actions={{ promote: false, archive: false }}
        newStreamProjectId={projectId}
      />
    </div>
  );
}
