// Machine names arrive in the forms the server and the graph use: identifiers
// ("system_prompt"), CLR type names ("LlmContext"), and authored labels that
// already carry spaces ("max iterations"). These helpers turn them into the text
// a surface shows, so a name reads as words rather than as an identifier.
// Display only: the wire keeps the name it sent, and nothing keys on this.

// Splits a machine name into its words. An underscore or a space separates two
// words, and so does a camelCase boundary. An acronym stays whole, so "LLMRef"
// splits into "LLM" and "Ref" rather than into four letters.
function splitWords(name: string): string[] {
  return name
    .replace(/([a-z0-9])([A-Z])/g, "$1 $2")
    .replace(/([A-Z]+)([A-Z][a-z])/g, "$1 $2")
    .split(/[\s_]+/)
    .filter((word) => word.length > 0);
}

// Config input names arrive as raw identifiers ("system_prompt"). Turn them
// into human labels ("System prompt") for display. Explicit labels (layout
// overrides) bypass this.
export function humanizeName(name: string): string {
  return name
    .split("_")
    .filter((word) => word.length > 0)
    .map((word) => word.charAt(0).toUpperCase() + word.slice(1))
    .join(" ");
}

// A type name is machine text: "ModelRef", "StringValue". Space the words, so a
// heading reads as a name rather than as an identifier. Case is left as the type
// declared it, so an acronym stays an acronym.
export function humanizeTypeName(typeName: string): string {
  return splitWords(typeName).join(" ");
}

// Every word capitalized: "llm_inference_request" -> "Llm Inference Request",
// "loop body" -> "Loop Body", "IntValue" -> "Int Value". For a line that reads as
// a title, where a name and a type sit side by side.
export function titleCaseName(name: string): string {
  return splitWords(name)
    .map((word) => word.charAt(0).toUpperCase() + word.slice(1))
    .join(" ");
}

// The hover hint a descriptor carries: "Name (Type)", with the declared hint
// appended when there is one. The heading stands alone when the descriptor
// declares no hint, so the hint is never an empty tail.
export function descriptorHint(name: string, typeName: string, hint: string): string {
  const heading = `${titleCaseName(name)} (${titleCaseName(typeName)})`;
  return hint.length > 0 ? `${heading}: ${hint}` : heading;
}
