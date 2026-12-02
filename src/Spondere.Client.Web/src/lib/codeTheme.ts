// Shiki theme for code blocks, mapped from the Moss & Stone palette
// (styles/tokens.css). Values are hex literals mirroring the tokens they
// name, because Shiki requires concrete colors; keeping them in this one
// object is what makes the mapping replaceable - a future theme picker swaps
// this export, never the rendering path. Sync with tokens.css by hand.
import type { ThemeRegistration } from "shiki";

export const codeTheme: ThemeRegistration = {
  name: "spondere",
  type: "dark",
  // --color-editor-text / --color-editor-bg
  fg: "#E8E6DF",
  bg: "#1A1510",
  settings: [
    {
      // comments - quiet, italic
      scope: ["comment", "punctuation.definition.comment"],
      settings: { foreground: "#9A9690", fontStyle: "italic" }, // ~--color-text-subtle on --color-editor-bg
    },
    {
      // strings
      scope: ["string"],
      settings: { foreground: "#C7872166" }, // = --color-warning-wash: rgb(199 135 33 / 0.4)
    },
    {
      // keywords, storage, control flow
      scope: ["keyword", "storage"],
      settings: { foreground: "#CCADD0" }, // --color-detail (orchid)
    },
    {
      // numbers, constants, booleans
      scope: ["constant"],
      settings: { foreground: "#C78021" }, // --color-warning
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
      settings: { foreground: "#6D96AF" }, // --color-info (steel blue)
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
      settings: { foreground: "#9DBD4A" }, // --color-primary
    },
    {
      // attributes, properties
      scope: ["entity.other.attribute-name", "support.type.property-name", "variable.other.property"],
      settings: { foreground: "#E8E6DF" }, // --color-editor-text
    },
    {
      // operators and punctuation read as structure, not content
      scope: ["keyword.operator", "punctuation"],
      settings: { foreground: "#B8B5B0" }, // ~--color-text-muted on --color-editor-bg
    },
  ],
};
