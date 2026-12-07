import { CircleCheck, CircleDotDashed, CircleStop, CircleX } from "lucide-react";
import { CollapsibleChip } from "../ui/CollapsibleChip";
import { MarkdownContent } from "./MarkdownContent";
import { ToolCallImageThumb } from "./ToolCallImageThumb";
import { useResolveContent } from "../../queries/useResolveContent";
import type { CollectionItem } from "../../types/projections";
import { readStringField, readContentParts } from "../../types/fieldAccess";

interface ToolCallChipProps {
  item: CollectionItem;
  open: boolean;
  onOpenChange: (open: boolean) => void;
}

// One tool call as a collapsible chip. Collapsed: a status icon plus the
// humanized tool name. Expanded: the arguments (one bullet per top-level
// argument, nested values as pretty JSON) and the result - an inline
// thumbnail for an image result, markdown for a text result, plain
// otherwise. Arguments and result are read from the request/result content
// arrays the projection stores - nothing about a specific tool is known here.
export function ToolCallChip({ item, open, onOpenChange }: ToolCallChipProps) {
  const toolName = readStringField(item, "tool_name") ?? "tool";
  const status = readStringField(item, "status") ?? "Running";
  const outcome = readStringField(item, "outcome") ?? null;
  const requestPart = readContentParts(item, "request_content_infos")[0] ?? null;
  const resultParts = readContentParts(item, "result_content_infos");
  const resultPart = resultParts[0] ?? null;
  const imagePart = resultParts.find((part) => part.mediaType === "Image") ?? null;
  const textPart = resultPart?.mediaType === "Text" ? resultPart : null;

  const { data: requestContent } = useResolveContent(requestPart?.contentRef ?? null, requestPart?.mediaType ?? null);
  const { data: resultContent } = useResolveContent(textPart?.contentRef ?? null, textPart?.mediaType ?? null);
  const requestText = requestContent?.mediaType === "Text" ? requestContent.data : null;
  const resultText = resultContent?.mediaType === "Text" ? resultContent.data : null;

  const args = parseToolCallArguments(requestText);
  const rendersMarkdown = hasMarkdownPathArgument(args);

  return (
    <CollapsibleChip
      className="tool-call-chip"
      open={open}
      onOpenChange={onOpenChange}
      header={
        <>
          <StatusIcon status={status} outcome={outcome} />
          <span className="tool-call-chip-name">{humanizeToolName(toolName)}</span>
        </>
      }
    >
      <div className="tool-call-detail">
        {args === null ? (
          <p className="tool-call-empty">Could not parse arguments.</p>
        ) : args.length > 0 ? (
          <ul className="tool-call-args">
            {args.map(([key, value]) => (
              <li key={key}>
                <span className="tool-call-arg-key">{humanizeToolName(key)}:</span>{" "}
                {formatArgValue(value)}
              </li>
            ))}
          </ul>
        ) : (
          <p className="tool-call-empty">No arguments.</p>
        )}
        {imagePart && (
          <div className="tool-call-result">
            <ToolCallImageThumb part={imagePart} />
          </div>
        )}
        {!imagePart && resultPart != null && resultPart.mediaType !== "Text" && (
          <div className="tool-call-result">
            <span className="tool-call-empty">
              Binary result ({resultPart.fileFormat ?? resultPart.mediaType.toLowerCase()})
            </span>
          </div>
        )}
        {resultText != null && (
          <div className="tool-call-result">
            {rendersMarkdown ? (
              <MarkdownContent text={resultText} />
            ) : (
              <pre className="tool-call-result-plain">{resultText}</pre>
            )}
          </div>
        )}
      </div>
    </CollapsibleChip>
  );
}

function StatusIcon({ status, outcome }: { status: string; outcome: string | null }) {
  if (status === "Running")
    return <CircleDotDashed size={14} className="tool-call-icon tool-call-icon--running" />;
  if (status === "Aborted")
    return <CircleX size={14} className="tool-call-icon tool-call-icon--danger" />;
  if (outcome === "EndRun")
    return <CircleStop size={14} className="tool-call-icon tool-call-icon--danger" />;
  if (outcome === "Failed")
    return <CircleX size={14} className="tool-call-icon tool-call-icon--danger" />;
  return <CircleCheck size={14} className="tool-call-icon tool-call-icon--success" />;
}

// "read_text_file" -> "Read Text File"
export function humanizeToolName(name: string): string {
  return name
    .split(/[_\-\s]+/)
    .filter(Boolean)
    .map((word) => word.charAt(0).toUpperCase() + word.slice(1))
    .join(" ");
}

// The request payload is the serialized ToolCall ({ id, name, arguments }),
// where arguments is a JSON string. Returns the argument entries, or null
// when the payload or its arguments do not parse.
function parseToolCallArguments(
  requestText: string | null | undefined,
): [string, unknown][] | null {
  if (!requestText) return null;
  try {
    const parsed = JSON.parse(requestText) as { arguments?: unknown };
    const raw = parsed.arguments;
    if (raw == null) return [];
    const args: unknown = typeof raw === "string" ? JSON.parse(raw) : raw;
    if (typeof args !== "object" || args === null || Array.isArray(args))
      return [["arguments", args]];
    return Object.entries(args as Record<string, unknown>);
  } catch {
    return null;
  }
}

// A result is markdown only when the call asked for a markdown document;
// anything else (source code, logs, JSON) reads better verbatim.
function hasMarkdownPathArgument(args: [string, unknown][] | null): boolean {
  if (!args) return false;
  return args.some(
    ([, value]) => typeof value === "string" && /\.(md|markdown|mdx)$/i.test(value.trim()),
  );
}

function formatArgValue(value: unknown) {
  if (value !== null && typeof value === "object") {
    return <pre className="tool-call-arg-json">{JSON.stringify(value, null, 2)}</pre>;
  }
  return <span className="tool-call-arg-value">{String(value)}</span>;
}
