// Token-count display. The hover label shows "in Y | out Z | (cache hits W)".
// The turn footer shows "Token Usage: In Y | Out Z | Cache hits W". The
// stream footer shows "Context Window X | Total In Y | Total Out Z |
// Total Cache Hits W". The hover label omits the cached segment when none
// were served from cache; both footers always show all three segments.

// Compact token count. Raw below 1K, one decimal below 100K ("10.3K"),
// rounded above ("127K", "1M").
export function formatTokens(n: number): string {
  if (n < 1000) return String(n);
  if (n < 100_000) return `${(n / 1000).toFixed(1)}K`;
  if (n < 1_000_000) return `${Math.round(n / 1000)}K`;
  return `${Math.round(n / 1_000_000)}M`;
}

// Signed compact token delta: "+1.2K", "-300", "+0".
export function formatDelta(n: number): string {
  const sign = n < 0 ? "-" : "+";
  return `${sign}${formatTokens(Math.abs(n))}`;
}

// "in Y | out Z | (cache hits W)", the hover-chip shape. Omits the cached
// segment when no tokens were served from cache. Pass { inputDisplay } to
// override the input segment, e.g. with a delta. The usage parameter is
// structural so callers may pass any object carrying the three counts.
export function formatUsage(
  usage: {
    inputTokens: number;
    outputTokens: number;
    cachedInputTokens: number;
  },
  options: { inputDisplay?: string } = {},
): string {
  const segments = [
    `in ${options.inputDisplay ?? formatTokens(usage.inputTokens)}`,
    `out ${formatTokens(usage.outputTokens)}`,
  ];
  if (usage.cachedInputTokens > 0) {
    segments.push(`(cache hits ${formatTokens(usage.cachedInputTokens)})`);
  }
  return segments.join(" | ");
}

// The turn footer: "Token Usage: In Y | Out Z | Cache hits W". The cached
// segment is always shown; a provider that reports no cache activity shows 0.
export function formatTurnUsage(usage: {
  inputTokens: number;
  outputTokens: number;
  cachedInputTokens: number;
}): string {
  return `Token Usage: In ${formatTokens(usage.inputTokens)} | Out ${formatTokens(usage.outputTokens)} | Cache hits ${formatTokens(usage.cachedInputTokens)}`;
}

// The stream footer: context window, total non-cached input, total output,
// and total cache hits across every call in the stream.
export function formatStreamTotals(totals: {
  contextWindow: number;
  totalIn: number;
  totalOut: number;
  totalCacheHits: number;
}): string {
  return [
    `Context Window ${formatTokens(totals.contextWindow)}`,
    `Total In ${formatTokens(totals.totalIn)}`,
    `Total Out ${formatTokens(totals.totalOut)}`,
    `Total Cache Hits ${formatTokens(totals.totalCacheHits)}`,
  ].join(" | ");
}
