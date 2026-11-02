import { useState } from 'react';
import { useHubs } from '../../connection/HubContext';
import { useQueryClient } from '@tanstack/react-query';
import { Button } from '../ui/Button';
import { FileSystemPickerModal } from './FileSystemPickerModal';
import { queryKeys } from '../../queries/keys';
import type { KbBindResult, KbSlot, Project } from '../../types/wire';

interface KnowledgeBasesSectionProps {
  project: Project;
}

// The project's knowledge base slots: a name and, once bound, the locations the
// slot's content lives at.
//
// Spondere stores locations, never content. Binding a slot writes the binding to
// the project and grants read-only access to each path, so the agent's later read
// has a permit. Unbinding clears the binding and leaves the grants: the user
// granted them, and removing a knowledge base must not silently revoke access.
//
// A server-scoped binding is stored but serves nothing in alpha, so it renders as
// unbound with the reason stated rather than as a dead binding.
export function KnowledgeBasesSection({ project }: KnowledgeBasesSectionProps) {
  const { roster } = useHubs();
  const queryClient = useQueryClient();
  const [bindingSlot, setBindingSlot] = useState<string | null>(null);
  const [refusal, setRefusal] = useState<string | null>(null);

  const refresh = async () => {
    await queryClient.invalidateQueries({ queryKey: queryKeys.project(project.id) });
    await queryClient.invalidateQueries({ queryKey: queryKeys.pathRules(project.id) });
  };

  const bind = async (slotName: string, path: string) => {
    setBindingSlot(null);
    const result = await roster.invoke<KbBindResult>('BindKb', project.id, slotName, [path]);
    setRefusal(result.succeeded ? null : result.message);
    await refresh();
  };

  const unbind = async (slotName: string) => {
    const result = await roster.invoke<KbBindResult>('UnbindKb', project.id, slotName);
    setRefusal(result.succeeded ? null : result.message);
    await refresh();
  };

  const boundState = (slot: KbSlot): { text: string; available: boolean } => {
    if (slot.binding === null) return { text: 'Unbound', available: false };

    if (slot.binding.scope === 'Server') {
      return { text: 'Unbound - server-side knowledge bases are not available yet', available: false };
    }

    return { text: slot.binding.paths.join(', '), available: true };
  };

  return (
    <div className="project-kb">
      {project.kbSlots.length === 0 && (
        <p className="project-section-empty">No knowledge base slots. A slot names a role; the binding points it at a location.</p>
      )}

      {refusal && <div className="project-kb-refusal">{refusal}</div>}

      {project.kbSlots.map((slot) => {
        const state = boundState(slot);

        return (
          <div key={slot.name} className="project-kb-row">
            <span className="project-kb-name">{slot.name}</span>
            <span className={state.available ? 'project-kb-state' : 'project-kb-state project-kb-state--unbound'}>
              {state.text}
            </span>
            <Button variant="ghost" size="s" onClick={() => setBindingSlot(slot.name)}>
              {state.available ? 'Change' : 'Bind'}
            </Button>
            {state.available && (
              <Button variant="ghost" size="s" tone="danger" onClick={() => void unbind(slot.name)}>
                Unbind
              </Button>
            )}
          </div>
        );
      })}

      <FileSystemPickerModal
        open={bindingSlot !== null}
        onClose={() => setBindingSlot(null)}
        title="Bind knowledge base"
        onSelect={(path) => {
          if (bindingSlot !== null) void bind(bindingSlot, path);
        }}
      />
    </div>
  );
}
