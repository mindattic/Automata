import { useEffect } from "react";
import { host } from "./host";
import { useSyncedLog } from "./panel/useRunLog";

declare global {
  interface Window {
    /** What AutoWebNav's `awn-observe status automata` reports for the panel. */
    __awnObserve?: () => {
      running: boolean;
      recording: boolean;
      attached: boolean;
      summary: string;
      log: readonly string[];
    };
  }
}

const LOG_LINES = 500;

/** The app's own account of itself for Live Observation, as bridge.js's `window.__awnObserve`: the run, the recording and
 * the log, all from the host, which has taken out what masked steps type. Mount it once. */
export function LiveObservation() {
  const run = host.useHostState("automata.run");
  const recording = host.useHostState("automata.recording")?.active ?? false;
  const attached = host.useHostState("automata.target")?.attached ?? false;
  const { buffer } = useSyncedLog();

  useEffect(() => {
    const running = run?.running ?? false;
    const failed = Object.values(run?.steps ?? {}).filter(({ status }) => status === "failed").length;
    const summary = [
      running ? (run?.pausedStepId ? "running (paused)" : "running") : "idle",
      ...(recording ? ["recording"] : []),
      ...(failed ? [`${String(failed)} step(s) failed`] : []),
    ].join(" · ");
    window.__awnObserve = () => ({
      running,
      recording,
      attached,
      summary,
      log: buffer.rows.slice(-LOG_LINES).map(({ line }) => line),
    });
    return () => {
      delete window.__awnObserve;
    };
  }, [run, recording, attached, buffer]);
  return null;
}
