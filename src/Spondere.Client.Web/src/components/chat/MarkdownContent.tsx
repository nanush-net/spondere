import Markdown from "react-markdown";
import remarkGfm from "remark-gfm";
import { memo, useMemo, type ComponentProps, type ReactNode } from "react";
import { InlineCode } from "./InlineCode";
import { CodeBlock } from "./CodeBlock";

type CodeProps = ComponentProps<"code">;

function isBlockCode(className: string | undefined, children: ReactNode): boolean {
  return (
    /language-/.test(className ?? "") ||
    (typeof children === "string" && children.endsWith("\n"))
  );
}

function languageOf(className: string | undefined): string | null {
  const match = /language-([\w-]+)/.exec(className ?? "");
  return match ? match[1] : null;
}

// Fenced blocks render through Shiki once the message is final; while a
// message streams they render as plain text so per-token re-highlighting
// doesn't resize the block (and the scroll geometry with it). Inline spans
// keep the chip behavior either way.
function Code({
  className,
  children,
  streaming,
  ...rest
}: CodeProps & { streaming: boolean }) {
  if (isBlockCode(className, children)) {
    return (
      <CodeBlock
        language={languageOf(className)}
        code={String(children ?? "")}
        streaming={streaming}
      />
    );
  }
  return (
    <InlineCode className={className} {...rest}>
      {children}
    </InlineCode>
  );
}

// Renders message text as Markdown (GFM: tables, strikethrough, task lists,
// autolinks). No rehype-raw, so raw HTML in model output is ignored - there is
// no innerHTML path and no sanitizer to maintain. The wrapper keeps the parser
// choice in one place; MessageBubble is its only consumer today.
// The `pre` override unwraps fenced blocks: CodeBlock renders its own <pre>.
//
// Memoized on text and streaming: a message that re-renders for another reason
// (content resolved, status label changed) does not re-parse text that did not
// change. A streaming message still parses on every token: its text changes.
export const MarkdownContent = memo(function MarkdownContent({
  text,
  streaming = false,
}: {
  text: string;
  streaming?: boolean;
}) {
  // Stable component identity per streaming state so react-markdown doesn't
  // remount the tree on every token. Links open in a new tab: following one
  // must never navigate the app away from an unsaved draft.
  const components = useMemo(
    () => ({
      code: (props: CodeProps) => <Code {...props} streaming={streaming} />,
      pre: ({ children }: { children?: ReactNode }) => <>{children}</>,
      a: (props: ComponentProps<"a">) => <a {...props} target="_blank" rel="noopener noreferrer" />,
    }),
    [streaming],
  );

  return (
    <div className="markdown-content">
      <Markdown remarkPlugins={[remarkGfm]} components={components}>
        {text}
      </Markdown>
    </div>
  );
});
