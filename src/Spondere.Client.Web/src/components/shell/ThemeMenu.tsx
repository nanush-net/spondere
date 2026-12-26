import { useCallback, useEffect, useState } from "react";
import { SunMoon } from "lucide-react";
import { OverflowMenu, type OverflowMenuItem } from "../ui/OverflowMenu";
import { useHubs } from "../../connection/HubContext";
import type { SetThemeResultDto, ThemeDto } from "../../types/preferences";
import { applyAndCacheTheme, storedTheme } from "../../lib/theme";

// Shown until the hub answers with the real catalog; matches the built-ins so
// the menu is usable offline of the list call.
const FALLBACK_THEMES: ThemeDto[] = [
  { id: "dark", displayName: "Dark", builtIn: true },
  { id: "light", displayName: "Light", builtIn: true },
  { id: "dark-gray", displayName: "Dark Gray", builtIn: true },
];

export function ThemeMenu() {
  const { preferences } = useHubs();
  const [themes, setThemes] = useState<ThemeDto[]>(FALLBACK_THEMES);
  const [active, setActive] = useState<string>(() => storedTheme());

  // Refetched on every open so themes dropped into the themes folder appear
  // without a page reload.
  const refreshThemes = useCallback(() => {
    preferences
      .invoke<ThemeDto[]>("ListThemes")
      .then((list) => {
        if (list.length > 0) setThemes(list);
      })
      .catch((error) => console.error("ListThemes failed:", error));
  }, [preferences]);

  useEffect(() => {
    refreshThemes();
  }, [refreshThemes]);

  const select = (themeId: string) => {
    preferences
      .invoke<SetThemeResultDto>("SetTheme", themeId)
      .then((result) => {
        if (!result.accepted) {
          console.error(`Theme '${themeId}' was refused: ${result.reason ?? "unknown reason"}`);
          return;
        }
        applyAndCacheTheme(themeId);
        setActive(themeId);
      })
      .catch((error) => console.error("SetTheme failed:", error));
  };

  const items: OverflowMenuItem[] = themes.map((theme) => ({
    label: theme.displayName,
    checked: theme.id === active,
    onSelect: () => select(theme.id),
  }));

  return <OverflowMenu items={items} label="Theme" triggerIcon={SunMoon} onOpen={refreshThemes} />;
}
