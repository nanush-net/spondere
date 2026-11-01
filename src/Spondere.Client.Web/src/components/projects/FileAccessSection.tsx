import { useState } from 'react';
import { useHubs } from '../../connection/HubContext';
import { useQueryClient } from '@tanstack/react-query';
import { FolderSearch, X } from 'lucide-react';
import { IconButton } from '../ui/IconButton';
import { Modal } from '../ui/Modal';
import { Tooltip } from '../ui/Tooltip';
import { AddCard } from './AddCard';
import { FileSystemPickerModal } from './FileSystemPickerModal';
import { ProjectSection } from './ProjectSection';
import { queryKeys } from '../../queries/keys';
import type { PathRule } from '../../types/wire';

interface FileAccessSectionProps {
  projectId: string;
  rules: PathRule[];
}

// What a rule's select offers. The three options are the rule's whole contract:
// whether it permits or refuses, and how much it grants when it permits. A deny
// rule carries an access that means nothing, because it refuses the path outright.
type RuleAccessChoice = 'ReadOnly' | 'ReadWrite' | 'Deny';

const RULE_ACCESS_LABEL: Record<RuleAccessChoice, string> = {
  ReadOnly: 'Read only',
  ReadWrite: 'Read write',
  Deny: 'Deny',
};

const RULE_ACCESS_MEANING: Record<RuleAccessChoice, string> = {
  ReadOnly: 'Read only: streams in this project may read the path and nothing else.',
  ReadWrite: 'Read write: streams in this project may read and change the path.',
  Deny: 'Deny: the path is refused, and a deny wins over any allow that names it.',
};

// The rule's select position, read from the rule. A deny is its own position; an
// allow reports the access it grants.
function accessChoiceOf(rule: PathRule): RuleAccessChoice {
  return rule.type === 'Deny' ? 'Deny' : rule.access;
}

// The rule a choice produces. Switching to deny keeps the stored access, which
// the rule no longer uses: rewriting it would change a value the user never
// touched.
function ruleWithChoice(rule: PathRule, choice: RuleAccessChoice): PathRule {
  if (choice === 'Deny') {
    return { ...rule, type: 'Deny' };
  }

  return { ...rule, type: 'Allow', access: choice };
}

// The project's filesystem rules: what its streams may reach, and how.
//
// The rule list is read from the client's policy folder through the hub, and
// every change goes back through the same single write path. The browser never
// touches the policy file - it is a protected zone.
export function FileAccessSection({ projectId, rules }: FileAccessSectionProps) {
  const { roster } = useHubs();
  const queryClient = useQueryClient();
  // The path of the rule whose location is being picked, so a browse fills that
  // row rather than adding another. The path is held rather than the rule, so the
  // row's current settings are read when the choice lands, not when it opened.
  // Null means no browse is in flight; the add path is its own state.
  const [pickingFor, setPickingFor] = useState<string | null>(null);
  const [adding, setAdding] = useState(false);

  const writeRules = async (next: PathRule[]) => {
    await roster.invoke('WritePathRules', projectId, next);
    await queryClient.invalidateQueries({ queryKey: queryKeys.pathRules(projectId) });
  };

  // A rule names a path that already exists, so adding one starts at the picker:
  // the path is chosen, not typed. The rule it writes allows read-write across
  // what is under the path, which is the broadest thing a rule can say and the
  // setting a user can then narrow from the row itself.
  const addRule = async (path: string, includeSubfolders: boolean) => {
    setAdding(false);
    await writeRules([
      ...rules.filter((rule) => rule.path !== path),
      { path, type: 'Allow', includeSubfolders, access: 'ReadWrite' },
    ]);
  };

  const removeRule = async (path: string) => {
    await writeRules(rules.filter((rule) => rule.path !== path));
  };

  // A path is the rule's identity, so changing one replaces the rule rather than
  // editing a field. The replacement goes last, which is what makes it win over
  // the rule it replaces: the store collapses two rules naming one path to the
  // last one given.
  //
  // The subfolders argument is the setting the change carries. A typed path keeps
  // the rule's own setting; a picked one takes the picker's, because the picker
  // offers that choice as part of choosing a location.
  const commitPath = async (previousPath: string, nextPath: string, includeSubfolders: boolean) => {
    const trimmed = nextPath.trim();
    if (trimmed.length === 0) return;

    const rule = rules.find((candidate) => candidate.path === previousPath);
    if (!rule) return;

    await writeRules([
      ...rules.filter((candidate) => candidate.path !== previousPath && candidate.path !== trimmed),
      { ...rule, path: trimmed, includeSubfolders },
    ]);
  };

  const changeChoice = async (path: string, choice: RuleAccessChoice) => {
    await writeRules(
      rules.map((rule) => (rule.path === path ? ruleWithChoice(rule, choice) : rule)),
    );
  };

  const changeSubfolders = async (path: string, includeSubfolders: boolean) => {
    await writeRules(
      rules.map((rule) => (rule.path === path ? { ...rule, includeSubfolders } : rule)),
    );
  };

  // The picker serves two origins: adding a rule, and changing one row's path.
  // Which one opened it decides where the choice lands.
  const handlePicked = (path: string, includeSubfolders: boolean) => {
    if (pickingFor !== null) {
      const previousPath = pickingFor;
      setPickingFor(null);
      void commitPath(previousPath, path, includeSubfolders);
      return;
    }

    void addRule(path, includeSubfolders);
  };

  const browsingRule = rules.find((rule) => rule.path === pickingFor);

  // The picker sits outside the section, not in its body: the body is unmounted
  // while the section is folded, and the add card that opens it is in that body.
  return (
    <>
      <ProjectSection title="File Access" count={rules.length}>
        <AddCard label="Add rule" onClick={() => setAdding(true)} />

        {rules.length === 0 && !adding && (
          <p className="project-section-empty">
            No rules. A stream reaches only the paths this project allows.
          </p>
        )}

        {rules.map((rule) => (
          <RuleRow
            key={rule.path}
            rule={rule}
            onPathCommit={(next) => void commitPath(rule.path, next, rule.includeSubfolders)}
            onBrowse={() => setPickingFor(rule.path)}
            onChoiceChange={(choice) => void changeChoice(rule.path, choice)}
            onSubfoldersChange={(include) => void changeSubfolders(rule.path, include)}
            onRemove={() => void removeRule(rule.path)}
          />
        ))}
      </ProjectSection>

      <FileSystemPickerModal
        open={adding || pickingFor !== null}
        onClose={() => {
          setAdding(false);
          setPickingFor(null);
        }}
        title={pickingFor !== null ? 'Change path' : 'Add path rule'}
        initialIncludeSubfolders={browsingRule?.includeSubfolders ?? true}
        onSelect={handlePicked}
      />
    </>
  );
}

interface RuleRowProps {
  rule: PathRule;
  onPathCommit: (next: string) => void;
  onBrowse: () => void;
  onChoiceChange: (choice: RuleAccessChoice) => void;
  onSubfoldersChange: (include: boolean) => void;
  onRemove: () => void;
}

// One rule, framed as a single row: the path it names, what it grants, and
// whether that covers what is under it.
//
// The path is the rule's identity, so it is a field rather than a label - a
// mistyped path is fixed in place instead of removed and re-entered - and it
// carries its own browse button for the case where the path is easier to pick
// than to type.
//
// The access select carries the deny option because it is the rule's whole
// contract: permit-read, permit-write, or refuse. Its label's tooltip states what
// the chosen option means, so the control teaches the policy it writes.
function RuleRow({
  rule,
  onPathCommit,
  onBrowse,
  onChoiceChange,
  onSubfoldersChange,
  onRemove,
}: RuleRowProps) {
  const [draft, setDraft] = useState(rule.path);
  const [confirmingRemove, setConfirmingRemove] = useState(false);
  const choice = accessChoiceOf(rule);

  // A rename lands through the hub, which returns the stored rule under its new
  // path. The field follows the stored value rather than holding the draft, so a
  // rejected write leaves the field showing what is actually stored.
  const [lastPath, setLastPath] = useState(rule.path);
  if (rule.path !== lastPath) {
    setLastPath(rule.path);
    setDraft(rule.path);
  }

  const commit = () => {
    if (draft.trim() === rule.path) return;
    onPathCommit(draft);
  };

  return (
    <div className="project-rule">
      <label className="project-rule-path">
        <span className="project-rule-label">Path</span>
        <input
          className="project-rule-path-input"
          value={draft}
          spellCheck={false}
          placeholder="Absolute path"
          onChange={(event) => setDraft(event.target.value)}
          onBlur={commit}
          onKeyDown={(event) => {
            if (event.key === 'Enter') commit();
            if (event.key === 'Escape') setDraft(rule.path);
          }}
        />
      </label>

      <label className="project-rule-field">
        <Tooltip content={RULE_ACCESS_MEANING[choice]}>
          <span className="project-rule-label">Access</span>
        </Tooltip>
        <select
          className="project-rule-select"
          value={choice}
          onChange={(event) => onChoiceChange(event.target.value as RuleAccessChoice)}
        >
          {(Object.keys(RULE_ACCESS_LABEL) as RuleAccessChoice[]).map((option) => (
            <option key={option} value={option}>
              {RULE_ACCESS_LABEL[option]}
            </option>
          ))}
        </select>
      </label>

      <label className="project-rule-check">
        <input
          type="checkbox"
          checked={rule.includeSubfolders}
          onChange={(event) => onSubfoldersChange(event.target.checked)}
        />
        <span className="project-rule-check-label">Include subfolders</span>
      </label>

      <div className="project-rule-actions">
        <IconButton
          icon={FolderSearch}
          tooltip="Browse for a path"
          size={26}
          iconSize={16}
          onClick={onBrowse}
        />
        <IconButton
          icon={X}
          tooltip="Remove rule"
          size={26}
          iconSize={16}
          onClick={() => setConfirmingRemove(true)}
        />
      </div>

      {/* Removing a rule takes away access the project's streams may depend on, and
          the loss is silent until something reaches a path that is no longer
          permitted. The confirmation names the path, so it says what is lost. */}
      <Modal
        open={confirmingRemove}
        onClose={() => setConfirmingRemove(false)}
        title="Remove rule"
        message={`Are you sure you want to remove the access rule for "${rule.path}"? The access rule it provide will be removed.`}
        buttons={[
          { label: 'Cancel', onClick: () => setConfirmingRemove(false) },
          {
            label: 'Remove',
            tone: 'danger',
            onClick: () => {
              setConfirmingRemove(false);
              onRemove();
            },
          },
        ]}
      />
    </div>
  );
}
