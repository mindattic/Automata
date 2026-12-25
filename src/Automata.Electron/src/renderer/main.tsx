import "@mindattic/electron-react/styles.css";
import "@mindattic/electron-shell/styles.css";
import { defineApp, mountApp, type AppDefinition } from "@mindattic/electron-shell";
import contract from "../../contract";
import { LiveObservation } from "./LiveObservation";
import { PanelPage } from "./pages/PanelPage";
import { SettingsTheme } from "./SettingsTheme";

const defined = defineApp({
  name: "Automata",
  pages: [{ id: "panel", title: "Automata", path: "/", keepAlive: true, component: PanelPage }],
});

/** The theme is MindAttic Vault's and Settings is the sidebar's dialog, so the kit's own ways to both are left out. */
const KIT_SETTINGS = new Set(["shell.settings", "shell.openSettings", "shell.changeTheme"]);
const app: AppDefinition = {
  ...defined,
  registry: {
    ...defined.registry,
    pages: defined.registry.pages.filter(({ id }) => !KIT_SETTINGS.has(id)),
    commands: defined.registry.commands.filter(({ id }) => !KIT_SETTINGS.has(id)),
  },
};

/** In the frame, which stays mounted on every page (About too). */
const everywhere = (
  <>
    <SettingsTheme />
    <LiveObservation />
  </>
);

mountApp(app, "#root", { contract, role: "electron", frame: { statusBarStart: everywhere } });
