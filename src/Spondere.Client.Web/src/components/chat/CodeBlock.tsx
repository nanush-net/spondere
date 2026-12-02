import { useShikiHighlighter } from "react-shiki";
import { bundledLanguages } from "shiki";
import { codeTheme } from "../../lib/codeTheme";

interface CodeBlockProps {
  language: string | null;
  code: string;
  // While the message is streaming, render plain text: re-highlighting on every
  // token would relayout the block (height shifts, scroll jitter). Highlighting
  // kicks in when the stream completes.
  streaming?: boolean;
}

// The plain block and the highlighted block must keep identical box metrics
// (font, line-height, padding) so the streaming -> final swap never changes
// scrollHeight and the viewport doesn't jump.
function PlainCode({ code }: { code: string }) {
  return (
    <pre>
      <code>{code}</code>
    </pre>
  );
}

function HighlightedCode({ language, code }: { language: string; code: string }) {
  const highlighted = useShikiHighlighter(code, language, codeTheme);
  // The highlighter loads grammars asynchronously; until it resolves, render
  // the same plain block so the swap never collapses the block.
  if (!highlighted) {
    return <PlainCode code={code} />;
  }
  return <>{highlighted}</>;
}

// Fenced code block rendered with Shiki. Unknown languages fall back to
// Shiki's built-in `text` grammar, so a bad fence never breaks the message.
export function CodeBlock({ language, code, streaming = false }: CodeBlockProps) {
  const trimmed = code.endsWith("\n") ? code.slice(0, -1) : code;
  const knownLanguage =
    language !== null && language in bundledLanguages ? language : "text";

  return (
    <div className="code-block">
      {streaming ? (
        <PlainCode code={trimmed} />
      ) : (
        <HighlightedCode language={knownLanguage} code={trimmed} />
      )}
    </div>
  );
}
