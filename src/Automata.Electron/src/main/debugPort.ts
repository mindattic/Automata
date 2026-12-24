import { createServer, type AddressInfo } from "node:net";
import { app } from "electron";

/** The port the WPF app's target pane prefers. */
const PREFERRED_PORT = 9371;
const PORT_SWITCH = "remote-debugging-port";
const ADDRESS_SWITCH = "remote-debugging-address";
const LOOPBACK = "127.0.0.1";

/**
 * The DevTools port for `createApp`: AUTOMATA_TARGET_CDP_PORT or the preferred one, or any free one when another program
 * (the WPF app, say) has it. `--remote-debugging-port=0` on the command line (Playwright's Electron launcher passes it)
 * lets Chromium pick a port it tells only stderr about, so a free port is named here in its place. Any other port given
 * there wins over this one. Call it before the app is ready, and not in a tour, for which the app opens none.
 */
export async function chooseDebugPort(): Promise<number> {
  // Whatever port is opened, only this computer reaches it.
  app.commandLine.appendSwitch(ADDRESS_SWITCH, LOOPBACK);
  if (app.commandLine.getSwitchValue(PORT_SWITCH) === "0") {
    const port = await tryPort(0);
    app.commandLine.appendSwitch(PORT_SWITCH, String(port));
    return port;
  }
  try {
    return await tryPort(asPort(process.env.AUTOMATA_TARGET_CDP_PORT) ?? PREFERRED_PORT);
  } catch {
    return tryPort(0);
  }
}

function tryPort(port: number): Promise<number> {
  return new Promise((resolve, reject) => {
    const probe = createServer();
    probe.once("error", reject);
    probe.listen({ host: LOOPBACK, port, exclusive: true }, () => {
      const { port: free } = probe.address() as AddressInfo;
      probe.close(() => {
        resolve(free);
      });
    });
  });
}

function asPort(value: string | undefined): number | undefined {
  const port = Number(value);
  return Number.isInteger(port) && port > 0 && port < 65536 ? port : undefined;
}

/** The DevTools port this run was started with; undefined when it has none (a tour). */
export function debugPort(): number | undefined {
  if (!app.commandLine.hasSwitch(PORT_SWITCH)) return undefined;
  const value = app.commandLine.getSwitchValue(PORT_SWITCH);
  const port = asPort(value);
  if (port !== undefined) return port;
  throw new Error(`Automata can't drive the target page: --remote-debugging-port=${value} is not a port number.`);
}
