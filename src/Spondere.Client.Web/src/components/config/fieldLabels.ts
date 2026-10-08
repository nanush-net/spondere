// Config input names arrive as raw identifiers ("system_prompt"). Turn them
// into human labels ("System Prompt") for display. Explicit labels (layout
// overrides) bypass this.
export function humanizeName(name: string): string {
  return name
    .split("_")
    .filter((word) => word.length > 0)
    .map((word) => word.charAt(0).toUpperCase() + word.slice(1))
    .join(" ");
}
