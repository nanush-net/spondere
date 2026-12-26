// Theme runtime. The preferences file in the client process is the source of
// truth; localStorage is a paint-time cache so the first frame can apply the
// stored theme before the hub answers (see the inline script in index.html).
// Keep the storage key and the apply logic in sync with that script.

export const THEME_STORAGE_KEY = "spondere-theme";
export const DEFAULT_THEME = "dark";

const BUILT_IN_THEMES = new Set(["dark", "light", "dark-gray"]);

// Returns the cached theme id, or the default when nothing usable is stored.
export function storedTheme(): string {
  try {
    return localStorage.getItem(THEME_STORAGE_KEY) ?? DEFAULT_THEME;
  } catch {
    return DEFAULT_THEME;
  }
}

// Caches the theme for the next first paint. Call after every successful
// apply; the hub remains the source of truth and reconciles on startup.
export function cacheTheme(id: string): void {
  try {
    localStorage.setItem(THEME_STORAGE_KEY, id);
  } catch {
    // Private browsing etc.: the session still themes correctly, it just
    // falls back to the default on the next load.
  }
}

// Applies a theme id to the document: built-ins set data-theme on <html>;
// user themes inject (or swap) a single stylesheet link pointing at the
// client-served themes folder. User themes are bare `:root { ... }` files that
// load after the built-in sheets, so they win the cascade.
export function applyTheme(id: string): void {
  const root = document.documentElement;
  const existing = document.getElementById("user-theme") as HTMLLinkElement | null;

  if (id.startsWith("user:")) {
    const file = id.slice("user:".length);
    const href = `/user-themes/${encodeURIComponent(file)}`;
    root.setAttribute("data-theme", "user");
    if (existing) {
      if (existing.getAttribute("href") !== href) {
        existing.setAttribute("href", href);
      }
    } else {
      const link = document.createElement("link");
      link.id = "user-theme";
      link.rel = "stylesheet";
      link.href = href;
      document.head.appendChild(link);
    }
    return;
  }

  existing?.remove();
  root.setAttribute("data-theme", BUILT_IN_THEMES.has(id) ? id : DEFAULT_THEME);
}

// Applies a theme and caches it for the next first paint.
export function applyAndCacheTheme(id: string): void {
  applyTheme(id);
  cacheTheme(id);
}
