import {
  useState,
  useEffect,
  useRef,
  type ComponentProps,
  type KeyboardEvent,
  type ReactElement,
} from "react";
import type { ExtraProps } from "react-markdown";
import { copyText } from "../../lib/clipboard";

type InlineCodeProps = ComponentProps<"code"> & ExtraProps;

// Renders an inline markdown <code> chip: click copies the text. Fenced
// blocks are routed to CodeBlock before they reach this component.
export function InlineCode({
  children,
  className,
}: InlineCodeProps): ReactElement {
  const [copied, setCopied] = useState(false);
  const copyTimer = useRef<number | null>(null);

  // Clear the pending "copied" reset on unmount.
  useEffect(() => {
    return () => {
      if (copyTimer.current !== null) window.clearTimeout(copyTimer.current);
    };
  }, []);

  const text = typeof children === "string" ? children : String(children ?? "");

  const copy = async () => {
    if (await copyText(text)) {
      setCopied(true);
      copyTimer.current = window.setTimeout(() => setCopied(false), 1200);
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
