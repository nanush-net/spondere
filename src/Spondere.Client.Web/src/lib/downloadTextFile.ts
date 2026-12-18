// Trigger a browser download of a text payload. The browser is the only place
// a file can reach the user's disk, so the saved-file mechanics live here and
// nowhere else.
export function downloadTextFile(filename: string, text: string): void {
  const blob = new Blob([text], { type: "application/json" });
  const url = URL.createObjectURL(blob);
  const anchor = document.createElement("a");
  anchor.href = url;
  anchor.download = filename;
  anchor.click();
  URL.revokeObjectURL(url);
}

// The download's file name derives from the archetype's display name, not its id.
export function archetypeFileName(name: string): string {
  const base = name.replace(/[^\p{L}\p{N}\- ]+/gu, "").trim();
  return `${base.length > 0 ? base : "archetype"}.json`;
}
