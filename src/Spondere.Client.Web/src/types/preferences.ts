// Wire types for client preferences (PreferencesHub).

export interface PreferencesDto {
  // Null when no theme is stored or the stored theme is no longer available.
  theme: string | null;
}

export interface ThemeDto {
  id: string; // "dark" | "light" | "dark-gray" | "user:<file name>.css"
  displayName: string;
  builtIn: boolean;
}

export interface SetThemeResultDto {
  accepted: boolean;
  reason: string | null;
}
