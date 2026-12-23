import { createApp } from "@mindattic/electron-main";

void createApp({
  name: "automata",
  title: "Automata",
  bridgeRole: "electron",
  window: { width: 1400, height: 1000 },
  backend: {
    appName: "Automata",
    devPath: "../Automata.UiHost/bin/Debug/net10.0/Automata.UiHost.exe",
  },
});
