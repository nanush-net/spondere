import { TriangleAlert } from "lucide-react";
import { Tooltip } from "./Tooltip";
import type { ConfigIssueDto } from "../../types/config";

interface ConfigIssueBadgeProps {
  issues: ConfigIssueDto[];
}

// Config validation warning: the profile has structural issues (e.g. an
// unconfigured model). Renders nothing when there are no issues, so callers
// can mount it unconditionally. The tooltip lists them. Shared by the catalog
// instance row and the stream viewport header.
export function ConfigIssueBadge({ issues }: ConfigIssueBadgeProps) {
  if (issues.length === 0) return null;

  return (
    <Tooltip
      content={
        <ul className="config-issue-badge-list">
          {issues.map((issue) => (
            <li key={issue.key}>{issue.message}</li>
          ))}
        </ul>
      }
      side="top"
      contentClassName="config-issue-badge-tooltip"
    >
      <span className="config-issue-badge" aria-label={`${issues.length} config issue(s)`}>
        <TriangleAlert size={12} />
      </span>
    </Tooltip>
  );
}
