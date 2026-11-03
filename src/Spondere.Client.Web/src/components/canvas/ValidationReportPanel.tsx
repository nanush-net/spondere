import { useValidationStore } from "../../store/validationStore";
import { issueNodeId } from "../../lib/graphTranslate";
import type { ValidationIssueDto } from "../../types/editor";

interface ValidationReportPanelProps {
  editorKey: string;
  onSelectNode: (nodeId: string) => void;
}

const NO_ISSUES: ValidationIssueDto[] = [];

// Docked validation pane: every issue, grouped by check category.
// Clicking an issue selects the node it points at (edge issues select their
// source node) and opens the inspector. Reads the one result set from
// validationStore - the same set the canvas markers and inspector render.
export function ValidationReportPanel({ editorKey, onSelectNode }: ValidationReportPanelProps) {
  const issues = useValidationStore((s) => s.issues[editorKey] ?? NO_ISSUES);

  if (issues.length === 0) {
    return (
      <div className="validation-panel">
        <div className="validation-panel__empty">No issues.</div>
      </div>
    );
  }

  const byCheck = new Map<string, ValidationIssueDto[]>();
  for (const issue of issues) {
    const group = byCheck.get(issue.check);
    if (group) group.push(issue);
    else byCheck.set(issue.check, [issue]);
  }

  return (
    <div className="validation-panel">
      {[...byCheck.entries()].map(([check, group]) => (
        <div className="validation-panel__group" key={check}>
          <div className="validation-panel__group-title">
            {check} <span className="validation-panel__count">{group.length}</span>
          </div>
          {group.map((issue, index) => {
            const nodeId = issueNodeId(issue);
            return (
              <button
                key={`${check}-${index}`}
                className="validation-panel__issue"
                disabled={nodeId === null}
                onClick={() => nodeId && onSelectNode(nodeId)}
              >
                <span className="validation-panel__problem">{issue.problem}</span>
                <span className="validation-panel__resolution">
                  <span className="validation-panel__resolution-label">Solution:</span>{" "}
                  {issue.resolution}
                </span>
              </button>
            );
          })}
        </div>
      ))}
    </div>
  );
}
