import { useState } from 'react';
import { Plus } from 'lucide-react';
import { Button } from '../ui/Button';
import { useArchetypes } from '../../queries/useArchetypes';
import { useCreateInstance } from '../../queries/useCreateInstance';

// Create an instance from an archetype. Sits above the table as its own raised
// section, so the surface opens with an action rather than a bare list. The
// archetype is required - an instance is an archetype plus a profile - and the
// name defaults to something readable rather than being required.
//
// When the surface is filtered to one archetype, that archetype is preselected -
// creating from where you are is the obvious intent, and the select stays
// editable so it never traps you.
export function CreateInstanceForm({ defaultArchetypeId }: { defaultArchetypeId?: string }) {
  const { data: archetypes, isLoading } = useArchetypes();
  const createInstance = useCreateInstance();
  const [archetypeId, setArchetypeId] = useState('');
  const [name, setName] = useState('');

  const options = archetypes ?? [];
  const effectiveArchetypeId = archetypeId || defaultArchetypeId || options[0]?.id || '';
  const canCreate = effectiveArchetypeId.length > 0 && !createInstance.isPending;

  const handleCreate = () => {
    if (!canCreate) return;

    const archetype = options.find((candidate) => candidate.id === effectiveArchetypeId);
    const fallbackName = archetype?.name ?? 'New Instance';

    createInstance.mutate(
      { archetypeId: effectiveArchetypeId, name: name.trim() || fallbackName },
      { onSuccess: () => setName('') },
    );
  };

  return (
    <section className="instance-create">
      <header className="instance-create-header">
        <span className="instance-create-title">New instance</span>
      </header>

      <div className="instance-create-row">
        <label className="instance-create-field">
          <span className="instance-create-label">Archetype</span>
          <select
            className="instance-create-input"
            value={effectiveArchetypeId}
            disabled={isLoading || options.length === 0}
            onChange={(event) => setArchetypeId(event.target.value)}
          >
            {options.length === 0 && <option value="">No archetypes yet</option>}
            {options.map((archetype) => (
              <option key={archetype.id} value={archetype.id}>
                {archetype.name ?? archetype.id.slice(0, 8)}
              </option>
            ))}
          </select>
        </label>

        <label className="instance-create-field instance-create-field--grow">
          <span className="instance-create-label">Name</span>
          <input
            className="instance-create-input"
            value={name}
            placeholder="Leave empty to use the archetype name"
            onChange={(event) => setName(event.target.value)}
            onKeyDown={(event) => {
              if (event.key === 'Enter') handleCreate();
            }}
          />
        </label>

        <Button variant="solid" tone="primary" icon={Plus} onClick={handleCreate} disabled={!canCreate}>
          Create instance
        </Button>
      </div>
    </section>
  );
}
