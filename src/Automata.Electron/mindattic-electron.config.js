/** Options for `mindattic-electron` (build, dev, release); everything left out is the kit's default. */
export default {
  appName: "Automata",
  main: { bundle: [/^@mindattic\//] },
  builder: {
    appId: "com.mindattic.automata",
    icon: "../../automata.ico",
    config: { productName: "Automata", executableName: "Automata.Electron" },
  },
};
