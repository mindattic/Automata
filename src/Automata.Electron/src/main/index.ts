import { createApp, MAIN_WINDOW_KEY, TOUR_SWITCH, WindowStateStore } from "@mindattic/electron-main";
import { TARGET_BROWSER } from "../targetView";
import { chooseDebugPort } from "./debugPort";
import { announceTarget, zoomTarget } from "./targetPage";

// The UiHost drives the target page over it. On 127.0.0.1 only, but open for as long as the app runs; a tour opens none.
// Awaited here, at the top level, so that Electron's ready event waits for it.
const remoteDebuggingPort = process.argv.includes(TOUR_SWITCH) ? undefined : await chooseDebugPort();

const starting = createApp({
  name: "automata",
  title: "Automata",
  bridgeRole: "electron",
  window: { width: 1400, height: 1000, minWidth: 900, minHeight: 600 },
  backend: {
    appName: "Automata",
    devPath: "../Automata.UiHost/bin/Debug/net10.0/Automata.UiHost.exe",
  },
  // The page tasks act on, with its own persistent partition, so a site's sign-in lasts. It opens blank. A new window
  // opens in the same view, and the page's dialogs are answered OK: a run has nobody to click them, and an open one
  // blocks every call into the page.
  browsers: { [TARGET_BROWSER]: { partition: "persist:target", popups: "pane", dialogs: "accept" } },
  mainRequests: { "automata.target.zoom": zoomTarget },
  ...(remoteDebuggingPort === undefined ? {} : { remoteDebuggingPort }),
});

void starting.then((kit) => {
  if (!kit) return;
  if (kit.backend) announceTarget(kit, kit.backend);
  // The first start opens at the screen's top left, as the WPF window; later ones where the window was last.
  if (kit.launch.info.tour || !new WindowStateStore().get(MAIN_WINDOW_KEY)) kit.mainWindow?.setPosition(0, 0);
});
