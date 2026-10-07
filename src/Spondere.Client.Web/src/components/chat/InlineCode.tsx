import {
  useState,
  type ComponentProps,
  type KeyboardEvent,
  type ReactElement,
} from "react";
import type { ExtraProps } from "react-markdown";
import { copyText } from "../../lib/clipboard";

type InlineCodeProps = ComponentProps<"code"> & ExtraProps;

// Renders one markdown <code>. Inline spans copy their text on click; fenced
// blocks keep the plain look. A fenced block arrives here as the <code> inside
// a <pre>: it carries a `language-*` class when the fence names a language, and
// its text always ends in a newline (mdast-util-to-hast appends one). Inline
// code has neither, so "no class and no trailing newline" separates them.
export function InlineCode({
  children,
  className,
}: InlineCodeProps): ReactElement {
  const [copied, setCopied] = useState(false);

  const isBlock =
    /language-/.test(className ?? "") ||
    (typeof children === "string" && children.endsWith("\n"));

  if (isBlock) {
    return <code className={className}>{children}</code>;
  }

  const text = typeof children === "string" ? children : String(children ?? "");

  const copy = async () => {
    if (await copyText(text)) {
      setCopied(true);
      window.setTimeout(() => setCopied(false), 1200);
    }
  };

  const handleClick = () => {
    // A drag-select across the span ends in a click; don't hijack it.
    if (window.getSelection()?.toString()) return;
    void copy();
  };

  const handleKeyDown = (event: KeyboardEvent<HTMLElement>) => {
    if (event.key !== "Enter" && event.key !== " ") return;
    event.preventDefault();
    void copy();
  };

  return (
    <code
      className={
        className ? `markdown-inline-code ${className}` : "markdown-inline-code"
      }
      role="button"
      tabIndex={0}
      aria-label="Copy code"
      onClick={handleClick}
      onKeyDown={handleKeyDown}
    >
      {children}
      {copied && <span className="markdown-inline-code-copied">copied</span>}
    </code>
  );
}
