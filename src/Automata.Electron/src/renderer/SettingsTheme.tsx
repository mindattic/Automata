import { useLayoutEffect } from "react";
import { setThemeChoice } from "@mindattic/electron-shell";
import { host } from "./host";

/**
 * Shows the theme MindAttic Vault holds, right when it is changed there. The shell keeps the last one shown and paints
 * the next start's first frame with it; one changed meanwhile is applied with the settings, before the sidebar shows.
 * Mount it once.
 */
export function SettingsTheme() {
  const theme = host.useHostState("automata.settings")?.theme;
  useLayoutEffect(() => {
    if (theme) setThemeChoice(theme);
  }, [theme]);
  return null;
}
