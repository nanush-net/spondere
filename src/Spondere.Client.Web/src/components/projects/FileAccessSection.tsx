import { useState } from 'react';
import { useHubs } from '../../connection/HubContext';
import { useQueryClient } from '@tanstack/react-query';
import { Button } from '../ui/Button';
import { FileSystemPickerModal } from './FileSystemPickerModal';
import { queryKeys } from '../../queries/keys';
import type { PathRule } from '../../types/wire';

interface FileAccessSectionProps {
  projectId: string;
  rules: PathRule[];
}

// The project's filesystem rules: what its streams may reach, and how.
//
// The rule list is read from the client's policy folder through the hub, and
// every change goes back through the same single write path. The browser never
// touches the policy file - it is a protected zone.
export function FileAccessSection({ projectId, rules }: FileAccessSectionProps) {
  const { roster } = useHubs();
  const queryClient = useQueryClient();
  const [picking, setPicking] = useState(false);

  const writeRules = async (next: PathRule[]) => {
    await roster.invoke('WritePathRules', projectId, next);
    await queryClient.invalidateQueries({ queryKey: queryKeys.pathRules(projectId) });
  };

  const addRule = async (path: string, includeSubfolders: boolean) => {
    setPicking(false);
    await writeRules([
      ...rules.filter((rule) => rule.path !== path),
      { path, type: 'Allow', includeSubfolders, access: 'ReadWrite' },
    ]);
  };

  const removeRule = async (path: string) => {
    await writeRules(rules.filter((rule) => rule.path !== path));
  };

  return (
    <div className="project-file-access">
      {rules.length === 0 && (
        <p className="project-section-empty">No rules. A stream reaches only the paths this project allows.</p>
      )}

      {rules.map((rule) => (
        <div key={rule.path} className="project-rule-row">
          <span className="project-rule-path">{rule.path}</span>
          <span className="project-rule-meta">
            {rule.type} · {rule.access}
            {rule.includeSubfolders ? ' · subfolders' : ''}
          </span>
          <Button variant="ghost" size="s" tone="danger" onClick={() => void removeRule(rule.path)}>
            Remove
          </Button>
        </div>
      ))}

      <Button variant="ghost" size="s" onClick={() => setPicking(true)}>
        Add rule
      </Button>

      <FileSystemPickerModal
        open={picking}
        onClose={() => setPicking(false)}
        title="Add path rule"
        onSelect={(path, includeSubfolders) => void addRule(path, includeSubfolders)}
      />
    </div>
  );
}
