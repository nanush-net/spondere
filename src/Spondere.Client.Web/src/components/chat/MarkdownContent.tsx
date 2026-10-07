import Markdown from "react-markdown";
import remarkGfm from "remark-gfm";
import { InlineCode } from "./InlineCode";

// Renders message text as Markdown (GFM: tables, strikethrough, task lists,
// autolinks). No rehype-raw, so raw HTML in model output is ignored - there is
// no innerHTML path and no sanitizer to maintain. The wrapper keeps the parser
// choice in one place; MessageBubble is its only consumer today.
// The `code` override makes inline code click-to-copy; block code is unchanged.
export function MarkdownContent({ text }: { text: string }) {
  return (
    <div className="markdown-content">
      <Markdown remarkPlugins={[remarkGfm]} components={{ code: InlineCode }}>
        {text}
      </Markdown>
    </div>
  );
}
