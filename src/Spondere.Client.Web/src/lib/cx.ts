// Class name composition. Filters falsy values and joins with spaces.
// Replaces ad-hoc filter(Boolean).join(" ") and template-literal patterns.
export function cx(...args: (string | false | null | undefined)[]): string {
  return args.filter(Boolean).join(" ");
}
