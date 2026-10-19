import { CatalogArchetypes } from './CatalogArchetypes';
import { useCatalogNavStore } from '../../store/catalogNavStore';

interface ArchetypesViewportProps {
  // Switch to the Instances viewport filtered to one archetype.
  onShowInstancesOfArchetype: (archetypeId: string) => void;
  onOpenArchetypeEditor: (archetypeId: string, name: string) => void;
}

// Archetypes viewport (outer tab). The entity is the surface: one viewport per
// catalog entity, so this holds the pane and nothing else - no inner tab layer,
// no catalog-level header.
export function ArchetypesViewport({
  onShowInstancesOfArchetype,
  onOpenArchetypeEditor,
}: ArchetypesViewportProps) {
  const highlightedArchetypeId = useCatalogNavStore((s) => s.highlightedArchetypeId);

  return (
    <div className="viewport-content">
      <div className="catalog-pane">
        <CatalogArchetypes
          onOpenArchetypeEditor={onOpenArchetypeEditor}
          onShowInstancesOfArchetype={onShowInstancesOfArchetype}
          highlightedArchetypeId={highlightedArchetypeId}
        />
      </div>
    </div>
  );
}
