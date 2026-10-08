import { ChevronRight, ChevronDown, Plus, Pencil } from 'lucide-react';
import { useState } from 'react';
import { Tooltip, TooltipTrigger, TooltipPortal, TooltipContent, TooltipArrow } from '@radix-ui/react-tooltip';
import { useHubs } from '../../connection/HubContext';
import { useArchetypes } from '../../queries/useArchetypes';
import { useInstances } from '../../queries/useInstances';
import type { Archetype, Instance } from '../../types/wire';

interface CatalogArchetypesProps {
  // Called after a new instance is created, to switch the pane to Instances.
  onInstanceCreated: () => void;
  // Called when an instance in the expanded list is clicked: switch to the
  // Instances pane and highlight it.
  onOpenInstance: (instanceId: string) => void;
  highlightedArchetypeId: string | null;
  // Open the graph editor for an archetype (existing), or for a new one when
  // isNew is true (the id is generated here).
  onOpenArchetypeEditor: (archetypeId: string, name: string, isNew?: boolean) => void;
}

// Catalog archetypes tab: every archetype, from the catalog query. Mirrors the
// instances pane - framed rows. Each row is collapsible and expands to the list
// of instances using that archetype; clicking one navigates to the Instances
// pane. A "+" button creates a new instance from the archetype.
export function CatalogArchetypes({
  onInstanceCreated,
  onOpenInstance,
  highlightedArchetypeId,
  onOpenArchetypeEditor,
}: CatalogArchetypesProps) {
  const { data: archetypes, isLoading } = useArchetypes();
  const { data: instances } = useInstances();

  if (isLoading) {
    return <span className="catalog-empty">Loading…</span>;
  }

  const instancesByArchetypeRef = new Map<string, Instance[]>();
  for (const instance of instances ?? []) {
    const existing = instancesByArchetypeRef.get(instance.archetypeRef);
    if (existing) existing.push(instance);
    else instancesByArchetypeRef.set(instance.archetypeRef, [instance]);
  }

  return (
    <div className="catalog-list">
      <button
        className="catalog-new-archetype"
        onClick={() => onOpenArchetypeEditor(crypto.randomUUID(), 'New Archetype', true)}
      >
        <Plus size={14} />
        New Archetype
      </button>

      {(!archetypes || archetypes.length === 0) && (
        <span className="catalog-empty">No archetypes.</span>
      )}

      {(archetypes ?? []).map((archetype) => (
        <CatalogArchetypeRow
          key={archetype.id}
          archetype={archetype}
          instances={instancesByArchetypeRef.get(archetype.id) ?? []}
          onInstanceCreated={onInstanceCreated}
          onOpenInstance={onOpenInstance}
          onOpenArchetypeEditor={onOpenArchetypeEditor}
          highlighted={highlightedArchetypeId === archetype.id}
        />
      ))}
    </div>
  );
}

interface CatalogArchetypeRowProps {
  archetype: Archetype;
  instances: Instance[];
  onInstanceCreated: () => void;
  onOpenInstance: (instanceId: string) => void;
  onOpenArchetypeEditor: (archetypeId: string, name: string, isNew?: boolean) => void;
  highlighted: boolean;
}

function CatalogArchetypeRow({
  archetype,
  instances,
  onInstanceCreated,
  onOpenInstance,
  onOpenArchetypeEditor,
  highlighted,
}: CatalogArchetypeRowProps) {
  const { roster } = useHubs();
  const [expanded, setExpanded] = useState(false);

  const displayName = archetype.name ?? archetype.id.slice(0, 8);

  // Empty profile (invariant 4): the user configures the model before running.
  const handleCreateInstance = async () => {
    const name = window.prompt('Instance name', 'New Instance');
    if (!name) return;
    await roster.invoke('CreateInstance', archetype.id, { values: {} }, name);
    onInstanceCreated();
  };

  return (
    <div className={`catalog-archetype-row-wrap${highlighted ? ' catalog-archetype-row-wrap--highlighted' : ''}`}>
      <div className="catalog-archetype-row">
        <button
          className="catalog-archetype-caret"
          onClick={() => setExpanded(!expanded)}
          aria-label={expanded ? 'Collapse' : 'Expand'}
        >
          {expanded ? <ChevronDown size={12} /> : <ChevronRight size={12} />}
        </button>
        <div className="catalog-archetype-main">
          <span className="catalog-archetype-name">{displayName}</span>
          <span className="catalog-archetype-meta">
            {instances.length} {instances.length === 1 ? 'instance' : 'instances'}
          </span>
        </div>
        <Tooltip>
          <TooltipTrigger asChild>
            <button
              className="catalog-archetype-action-btn"
              onClick={() => onOpenArchetypeEditor(archetype.id, displayName)}
              aria-label={`Edit ${displayName}`}
            >
              <Pencil size={14} />
            </button>
          </TooltipTrigger>
          <TooltipPortal>
            <TooltipContent className="spondere-tooltip-content" side="top" sideOffset={4}>
              Edit graph
              <TooltipArrow className="spondere-tooltip-arrow" />
            </TooltipContent>
          </TooltipPortal>
        </Tooltip>
        <Tooltip>
          <TooltipTrigger asChild>
            <button
              className="catalog-archetype-action-btn"
              onClick={() => void handleCreateInstance()}
              aria-label={`New instance from ${displayName}`}
            >
              <Plus size={14} />
            </button>
          </TooltipTrigger>
          <TooltipPortal>
            <TooltipContent className="spondere-tooltip-content" side="top" sideOffset={4}>
              New instance
              <TooltipArrow className="spondere-tooltip-arrow" />
            </TooltipContent>
          </TooltipPortal>
        </Tooltip>
      </div>
      {expanded && (
        <div className="catalog-archetype-instances">
          {instances.length === 0 && (
            <span className="catalog-empty catalog-empty--inline">No instances.</span>
          )}
          {instances.map((instance) => (
            <button
              key={instance.id}
              className="catalog-archetype-instance"
              onClick={() => onOpenInstance(instance.id)}
            >
              {instance.name ?? 'Unnamed instance'}
            </button>
          ))}
        </div>
      )}
    </div>
  );
}
