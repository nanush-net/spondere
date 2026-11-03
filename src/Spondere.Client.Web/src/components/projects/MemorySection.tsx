import { useState } from 'react';
import { useQueryClient } from '@tanstack/react-query';
import { useHubs } from '../../connection/HubContext';
import { queryKeys } from '../../queries/keys';
import { Button } from '../ui/Button';
import type { Project } from '../../types/entities';

interface MemorySectionProps {
  project: Project;
}

// The project's memory: the blackboard.
//
// The project carries the blackboard's path, not its contents. Memory is what an
// agent writes, and this surface is where the user points it at a file. Reading
// that file is a file operation on whichever machine the path names, so it is not
// this surface's job.
export function MemorySection({ project }: MemorySectionProps) {
  const { entity } = useHubs();
  const queryClient = useQueryClient();
  const [editing, setEditing] = useState(false);
  const [draft, setDraft] = useState(project.blackboardPath);

  const commit = async () => {
    setEditing(false);
    await entity.invoke('UpdateProjectBlackboardPath', project.id, draft.trim());
    await queryClient.invalidateQueries({ queryKey: queryKeys.project(project.id) });
  };

  return (
    <div className="project-memory">
      <div className="project-memory-header">
        <span className="project-memory-label">Blackboard path</span>
        <Button
          variant="ghost"
          size="s"
          onClick={() => {
            if (editing) {
              void commit();
              return;
            }

            setDraft(project.blackboardPath);
            setEditing(true);
          }}
        >
          {editing ? 'Done' : 'Edit'}
        </Button>
      </div>

      {editing ? (
        <input
          className="text-input text-input--single"
          value={draft}
          autoFocus
          placeholder="Absolute path of the blackboard file"
          onChange={(event) => setDraft(event.target.value)}
          onKeyDown={(event) => {
            if (event.key === 'Enter') void commit();
          }}
        />
      ) : (
        <span className="project-memory-path">
          {project.blackboardPath.length > 0 ? project.blackboardPath : 'Not designated'}
        </span>
      )}
    </div>
  );
}
