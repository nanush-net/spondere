import { useState } from 'react';
import { useQueryClient } from '@tanstack/react-query';
import { Button } from '../ui/Button';
import { InputModal } from '../ui/InputModal';
import { MarkdownField } from './MarkdownField';
import { useHubs } from '../../connection/HubContext';
import { queryKeys } from '../../queries/keys';
import type { Directive, Project } from '../../types/wire';

interface DirectivesSectionProps {
  project: Project;
}

// The project's standing instructions: one named directive each, applied to all
// work in the project.
//
// Directives are project context, not skills. A skill is a reusable prompt
// fragment picked per instance; a directive belongs to the project and applies
// wherever its streams run.
export function DirectivesSection({ project }: DirectivesSectionProps) {
  const { roster } = useHubs();
  const queryClient = useQueryClient();
  const [naming, setNaming] = useState(false);

  // The write returns the updated project, so the one cache entry it belongs to is
  // refreshed here rather than by a push.
  const save = async (directives: Directive[]) => {
    await roster.invoke('UpdateProjectDirectives', project.id, directives);
    await queryClient.invalidateQueries({ queryKey: queryKeys.project(project.id) });
  };

  const addDirective = (name: string) => {
    setNaming(false);
    void save([...project.directives, { name, text: '' }]);
  };

  const setText = (index: number, text: string) => {
    const updated = project.directives.map((directive, current) =>
      current === index ? { ...directive, text } : directive,
    );
    void save(updated);
  };

  const remove = (index: number) => {
    void save(project.directives.filter((_, current) => current !== index));
  };

  return (
    <div className="project-directives">
      {project.directives.length === 0 && (
        <p className="project-section-empty">No directives. A directive applies to all work in the project.</p>
      )}

      {project.directives.map((directive, index) => (
        <div key={`${directive.name}-${index}`} className="project-directive">
          <div className="project-directive-header">
            <span className="project-directive-name">{directive.name}</span>
            <Button variant="ghost" size="s" tone="danger" onClick={() => remove(index)}>
              Remove
            </Button>
          </div>
          <MarkdownField
            value={directive.text}
            onCommit={(text) => setText(index, text)}
            emptyLabel="No text."
          />
        </div>
      ))}

      <Button variant="ghost" size="s" onClick={() => setNaming(true)}>
        Add directive
      </Button>

      <InputModal
        open={naming}
        onClose={() => setNaming(false)}
        title="New directive"
        label="Directive name"
        submitLabel="Add"
        onSubmit={addDirective}
      />
    </div>
  );
}
