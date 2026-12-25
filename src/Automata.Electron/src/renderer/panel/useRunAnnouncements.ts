import { useEffect, useRef } from "react";
import type { StateOf } from "@mindattic/electron-bridge/contract";
import type contract from "../../../contract";
import { host } from "../host";
import { announce } from "./announce";

type Run = StateOf<typeof contract, "automata.run">;

/** Says what a run came to, as bridge.js. Of the steps only the failures: every step would bury the one that matters. */
export function useRunAnnouncements(): void {
  const run = host.useHostState("automata.run");
  const before = useRef<Run>(undefined);
  useEffect(() => {
    const was = before.current;
    before.current = run;
    // What was going on before this window opened is on the screen, not news.
    if (!was || !run) return;
    if (run.running && !was.running) announce("Run started.");
    for (const [id, { status, message }] of Object.entries(run.steps)) {
      if (status !== "failed" || was.steps[id]?.status === "failed") continue;
      announce(`Step failed: ${(message ?? "no detail given").replace(/\.$/, "")}.`);
    }
    if (run.pausedStepId !== null && run.pausedStepId !== was.pausedStepId) {
      announce("Run paused — press Continue to resume.");
    }
    if (!run.running && was.running) announce("Run finished.");
  }, [run]);
}
