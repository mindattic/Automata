import { BridgeClient, BridgeConnection } from "@mindattic/electron-bridge";
import type { ResultOf } from "@mindattic/electron-bridge/contract";
import { loopbackEndpoint } from "@mindattic/electron-bridge/main";
import { withPageAddresses, type BackendSupervisor, type MainRequestHandler, type MindAtticApp } from "@mindattic/electron-main";
import { app, webContents, type WebContents } from "electron";
import type contract from "../../contract";
import { TARGET_BROWSER } from "../targetView";
import { debugPort } from "./debugPort";

/** The UiHost gives attaching 30 s, after any attaching already going. */
const ATTACH_TIMEOUT_MS = 90_000;
const RETRY_MS = 10_000;

// A page's address may hold what a masked step typed, so its query is cut before the text is logged.
const messageOf = (error: unknown): string => withPageAddresses(error instanceof Error ? error.message : String(error));

/**
 * `automata.target.zoom { targetId, factor }`: the UiHost zooms the page it drives, which DevTools can't. Only the view
 * it names, and only while that is the target view.
 */
export const zoomTarget: MainRequestHandler = ({ targetId, factor }) => {
  const page = typeof targetId === "string" ? webContents.fromDevToolsTargetId(targetId) : undefined;
  if (!page || !targets.has(page)) throw new Error("The target page to zoom has closed.");
  if (typeof factor !== "number" || !(factor >= 0.25 && factor <= 5)) throw new Error("A page zooms from 25% to 500%.");
  page.setZoomFactor(factor);
};
const targets = new WeakSet<WebContents>();

/**
 * Tells the UiHost which page is the target view's, by its DevTools target id, each time one opens and each time a
 * UiHost connects (it may have restarted). The UiHost attaches to that page and no other.
 */
export function announceTarget(kit: MindAtticApp, backend: BackendSupervisor): void {
  const log = kit.logger.forCategory("target");
  const client = new BridgeClient({
    transport: async () => {
      await backend.refresh();
      return loopbackEndpoint(backend.target)();
    },
    token: backend.token,
    client: "electron-main",
    role: "electron",
  });
  const connection = new BridgeConnection(client, { retryUnauthorizedOnce: true });
  let connected = false;
  let retry: NodeJS.Timeout | undefined;
  let lastProblem: string | undefined;

  const attach = async (page: WebContents): Promise<string | null> => {
    const port = debugPort();
    const params = { targetId: page.getOrCreateDevToolsTargetId(), ...(port === undefined ? {} : { debugPort: port }) };
    const answer = await connection.call("automata.target.attach", params, { timeoutMs: ATTACH_TIMEOUT_MS });
    return (answer as ResultOf<typeof contract, "automata.target.attach">).error;
  };

  const announce = async (): Promise<void> => {
    clearTimeout(retry);
    const page = kit.browsers.get(TARGET_BROWSER);
    if (!connected || !page || page.isDestroyed()) return;
    targets.add(page);
    const problem = await attach(page).catch(messageOf);
    if (problem !== null) {
      if (problem !== lastProblem) log("warn", `The UiHost isn't driving the target page: ${withPageAddresses(problem)}`);
      clearTimeout(retry);
      retry = setTimeout(() => void announce(), RETRY_MS);
    }
    lastProblem = problem ?? undefined;
  };

  connection.status.subscribe(({ state }) => {
    connected = state === "open";
    void announce();
  });
  app.on("web-contents-created", (_event, contents) => {
    // The kit lists the view right after its page is made.
    setImmediate(() => {
      if (kit.browsers.get(TARGET_BROWSER) === contents) void announce();
    });
  });
  app.on("will-quit", () => {
    clearTimeout(retry);
    connection.stop();
  });
  void connection.start();
}
