// Copies text to the system clipboard.
//
// Spondere is served from a secure context (localhost / https), so
// navigator.clipboard is always present. The write can still be rejected
// (focus loss, permissions policy) - that is an expected outcome, so it is
// reported as `false` rather than thrown.
export async function copyText(text: string): Promise<boolean> {
  if (!navigator.clipboard) return false;
  try {
    await navigator.clipboard.writeText(text);
    return true;
  } catch {
    return false;
  }
}
