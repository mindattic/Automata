import { useEffect, useRef } from "react";
import { host } from "./host";

declare global {
  interface Window {
    /** What AutoWebNav's `awn-observe status automata` reports for the panel. */
    __awnObserve?: () => { running: boolean; recording: boolean; attached: boolean; summary: string; log: readonly string[] };
  }
}

const LOG_LINES = 500;

/** The app's own account of itself for Live Observation, as bridge.js's `window.__awnObserve`: the run, the recording and
 * the log, all from the host, which has taken out what masked steps type. Mount it once. */
export function LiveObservation() {
  const run = host.useHostState("automata.run");
  const recording = host.useHostState("automata.recording")?.active ?? false;
  const attached = host.useHostState("automata.target")?.attached ?? false;
  const { state: connection } = host.useConnectionState();
  const { call: readLog } = host.useHostCall("automata.log.read");
  const log = useRef<{ next: number; lines: string[] }>({ next: 1, lines: [] });

  host.useHostEvent("automata.log.lines", ({ firstSequence, lines }) => {
    const { next, lines: held } = log.current;
    // The first read and the events overlap.
    const fresh = lines.slice(Math.max(0, next - firstSequence));
    if (fresh.length === 0) return;
    log.current = { next: firstSequence + lines.length, lines: [...held, ...fresh].slice(-LOG_LINES) };
  });
  // Again after a reconnect: it may be to a new host, whose lines count from 1.
  useEffect(() => {
    if (connection !== "open") return;
    void readLog({ after: 0 }).then((read) => {
      if (read) log.current = { next: read.firstSequence + read.lines.length, lines: read.lines.slice(-LOG_LINES) };
    });
  }, [connection, readLog]);

  useEffect(() => {
    const running = run?.running ?? false;
    const failed = Object.values(run?.steps ?? {}).filter(({ status }) => status === "failed").length;
    const summary = [
      running ? (run?.pausedStepId ? "running (paused)" : "running") : "idle",
      ...(recording ? ["recording"] : []),
      ...(failed ? [`${String(failed)} step(s) failed`] : []),
    ].join(" · ");
    window.__awnObserve = () => ({ running, recording, attached, summary, log: [...log.current.lines] });
    return () => {
      delete window.__awnObserve;
    };
  }, [run, recording, attached]);
  return null;
}
