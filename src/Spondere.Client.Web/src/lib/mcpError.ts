// The one place a hub-call failure becomes a readable line. Hub exceptions
// arrive with their message intact; anything else falls back to a generic line.
export function mcpErrorMessage(error: unknown): string {
  if (error instanceof Error && error.message) return error.message;
  return "The client could not complete the request.";
}
