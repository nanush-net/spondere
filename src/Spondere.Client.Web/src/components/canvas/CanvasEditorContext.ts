import { createContext } from "react";

// The editor (archetype) the canvas belongs to, provided by GraphCanvas.
// Editable node types read it to reach the document; null on the read-only
// live canvas, which disables editing affordances.
export const CanvasEditorContext = createContext<string | null>(null);
