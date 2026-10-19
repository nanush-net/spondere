import { useState } from 'react';
import { useRoster } from '../../queries/useRoster';
import { useInstances } from '../../queries/useInstances';
import { useArchetypes } from '../../queries/useArchetypes';
import { CatalogInstanceCard } from './CatalogInstanceCard';
import { CreateInstanceForm } from './CreateInstanceForm';
import { InstanceSearchBar, type SearchSuggestion } from './InstanceSearchBar';
import { groupBy } from '../../lib/groupBy';
import type { EventStream, Promoted } from '../../types/wire';

interface CatalogInstancesProps {
  onOpenStream: (stream: EventStream, promoted: Promoted) => void;
  onOpenConfig: (instanceId: string, archetypeId: string, title: string) => void;
  onOpenArchetype: (archetypeId: string) => void;
  highlightedInstanceId: string | null;
  // The archetypes the surface is scoped to. Empty shows everything.
  filterArchetypeIds: string[];
  onRemoveFilter: (archetypeId: string) => void;
  onAddFilter: (archetypeId: string) => void;
  // Blink an instance row and bring it into view.
  onHighlightInstance: (instanceId: string) => void;
}

// Catalog instances pane: every instance (promoted or not), from the catalog
// query - not the roster. A create section opens the surface, then the
// instances as a single column of cards - one per row, capped by the surface's
// content column so the card spans a readable measure rather than a wide
// screen's full width.
//
// Search and the archetype filters are one control: the field takes free text,
// and each archetype the surface is scoped to rides inside it as a tag. The
// search reaches both instances and archetypes, so the field can also add a
// filter without leaving it.
export function CatalogInstances({
  onOpenStream,
  onOpenConfig,
  onOpenArchetype,
  highlightedInstanceId,
  filterArchetypeIds,
  onRemoveFilter,
  onAddFilter,
  onHighlightInstance,
}: CatalogInstancesProps) {
  const { data: instances, isLoading } = useInstances();
  const { data: rosterData } = useRoster();
  const { data: archetypes } = useArchetypes();
  const [search, setSearch] = useState('');

  const archetypeNameById = new Map<string, string>();
  for (const archetype of archetypes ?? []) {
    archetypeNameById.set(archetype.id, archetype.name ?? archetype.id.slice(0, 8));
  }

  const promotedByInstanceRef = new Map<string, Promoted>();
  for (const promoted of rosterData?.promoted ?? []) {
    promotedByInstanceRef.set(promoted.instanceRef, promoted);
  }

  const streamsByInstanceRef = groupBy(
    (rosterData?.streams ?? []).filter((stream) => stream.instanceRef !== null),
    (stream) => stream.instanceRef as string,
  );

  const filters = filterArchetypeIds.map((id) => ({
    id,
    name: archetypeNameById.get(id) ?? id.slice(0, 8),
  }));

  const query = search.trim().toLowerCase();

  // Two filters, applied in order: the archetype scope, then the text. The text
  // matches the instance's name, its description, and the name of its archetype
  // - the three things a person remembers about an instance they are looking
  // for. Matching the archetype name is what lets "search all the chat ones"
  // work without first scoping the surface.
  const visibleInstances = (instances ?? [])
    .filter(
      (instance) =>
        filterArchetypeIds.length === 0 || filterArchetypeIds.includes(instance.archetypeRef),
    )
    .filter((instance) => {
      if (!query) return true;
      const name = (instance.name ?? '').toLowerCase();
      const description = (instance.description ?? '').toLowerCase();
      const archetypeName = (archetypeNameById.get(instance.archetypeRef) ?? '').toLowerCase();
      return name.includes(query) || description.includes(query) || archetypeName.includes(query);
    });

  // The autocomplete offers both kinds of match, archetypes first: there are
  // fewer of them, and picking one scopes the whole table, which is a bigger
  // move than filling in a single name.
  const instanceCountByArchetypeRef = new Map<string, number>();
  for (const instance of instances ?? []) {
    instanceCountByArchetypeRef.set(
      instance.archetypeRef,
      (instanceCountByArchetypeRef.get(instance.archetypeRef) ?? 0) + 1,
    );
  }

  const archetypeSuggestions: SearchSuggestion[] = query
    ? (archetypes ?? [])
        .filter((archetype) => {
          const name = (archetype.name ?? archetype.id.slice(0, 8)).toLowerCase();
          return name.includes(query) && !filterArchetypeIds.includes(archetype.id);
        })
        .slice(0, 4)
        .map((archetype) => ({
          kind: 'archetype',
          id: archetype.id,
          name: archetype.name ?? archetype.id.slice(0, 8),
          instanceCount: instanceCountByArchetypeRef.get(archetype.id) ?? 0,
        }))
    : [];

  const instanceSuggestions: SearchSuggestion[] = visibleInstances.slice(0, 8).map((instance) => ({
    kind: 'instance',
    id: instance.id,
    name: instance.name ?? 'Unnamed instance',
    archetypeName: archetypeNameById.get(instance.archetypeRef) ?? null,
  }));

  const suggestions: SearchSuggestion[] = [...archetypeSuggestions, ...instanceSuggestions];

  // Picking an archetype adds a scope tag and clears the text, so the field is
  // ready for the next narrowing. Picking an instance fills its name in - the
  // table narrows to it, and the row is what the eye then lands on.
  const handleSelectSuggestion = (suggestion: SearchSuggestion) => {
    if (suggestion.kind === 'archetype') {
      onAddFilter(suggestion.id);
      setSearch('');
      return;
    }

    setSearch(suggestion.name);
    onHighlightInstance(suggestion.id);
  };

  const noResultsAtAll = !isLoading && (instances ?? []).length === 0;
  const filteredToNothing = !isLoading && visibleInstances.length === 0 && !noResultsAtAll;

  const emptyMessage = () => {
    if (query) return `No instances match "${search.trim()}".`;
    if (filters.length === 1) return `No instances of ${filters[0].name} yet. Create one above.`;
    if (filters.length > 1) {
      return `No instances of ${filters.map((filter) => filter.name).join(' or ')} yet. Create one above.`;
    }
    return 'No instances yet. Create one above.';
  };

  return (
    <div className="instance-surface">
      <CreateInstanceForm defaultArchetypeId={filterArchetypeIds[0]} />

      <InstanceSearchBar
        value={search}
        onChange={setSearch}
        suggestions={suggestions}
        onSelectSuggestion={handleSelectSuggestion}
        filters={filters}
        onRemoveFilter={onRemoveFilter}
      />

      {isLoading && <span className="catalog-empty">Loading…</span>}

      {noResultsAtAll && (
        <span className="catalog-empty">No instances yet. Create one above.</span>
      )}

      {filteredToNothing && <span className="catalog-empty">{emptyMessage()}</span>}

      {!isLoading && visibleInstances.length > 0 && (
        <section className="instance-section">
          <header className="instance-section-header">
            <span className="instance-section-title">Instances</span>
            <span className="instance-section-count">{visibleInstances.length}</span>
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
              {visibleInstances.map((instance) => (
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
                />
              ))}
            </div>
          </div>
        </section>
      )}
    </div>
  );
}
