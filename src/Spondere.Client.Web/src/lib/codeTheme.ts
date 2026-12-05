// Shiki theme for code blocks. What lives here is the grouping - which TextMate
// scopes read as a comment, a keyword, a call - because Shiki consumes that as
// data. Every color is a variable resolved by
// styles/components/chat/code-theme.css, so the palette stays in tokens.css and
// nothing is hand-synced.
import type { ThemeRegistration } from "shiki";

export const codeTheme: ThemeRegistration = {
  name: "spondere",
  type: "dark",
  fg: "var(--code-fg)",
  bg: "var(--code-bg)",
  settings: [
    {
      // comments - quiet, italic
      scope: ["comment", "punctuation.definition.comment"],
      settings: { foreground: "var(--code-token-comment)", fontStyle: "italic" },
    },
    {
      // strings
      scope: ["string"],
      settings: { foreground: "var(--code-token-string)" },
    },
    {
      // keywords, storage, control flow
      scope: ["keyword", "storage"],
      settings: { foreground: "var(--code-token-keyword)" },
    },
    {
      // numbers, constants, booleans
      scope: ["constant"],
      settings: { foreground: "var(--code-token-constant)" },
    },
    {
      // functions, methods
      scope: [
        "entity.name.function",
        "support.function",
        "variable.function",
        "meta.function-call",
        "entity.name.method",
      ],
      settings: { foreground: "var(--code-token-function)" },
    },
    {
      // types, classes, structs, tags
      scope: [
        "entity.name.type",
        "entity.name.class",
        "support.type",
        "support.class",
        "entity.name.tag",
      ],
      settings: { foreground: "var(--code-token-type)" },
    },
    {
      // attributes, properties
      scope: ["entity.other.attribute-name", "support.type.property-name", "variable.other.property"],
      settings: { foreground: "var(--code-token-property)" },
    },
    {
      // operators and punctuation read as structure, not content
      scope: ["keyword.operator", "punctuation"],
      settings: { foreground: "var(--code-token-punctuation)" },
    },
  ],
};
