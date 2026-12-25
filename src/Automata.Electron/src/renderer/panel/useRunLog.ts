import { useCallback, useEffect, useRef, useState } from "react";
import { flushSync } from "react-dom";
import type { BridgeError } from "@mindattic/electron-bridge";
import { host } from "../host";
import { LogBuffer, type RunLogRow } from "./logBuffer";

export interface SyncedLog {
  readonly buffer: LogBuffer;
  /** Why the lines written before now could not be loaded. */
  readonly error: BridgeError | undefined;
  readonly retry: () => void;
}

/** The host's log, kept whole over a page reload, a reconnect and a host restart. `onChange` hears every change. */
export function useSyncedLog(onChange?: () => void): SyncedLog {
  const connection = host.useConnectionState();
  const { call: readLog, error } = host.useHostCall("automata.log.read");
  const [buffer] = useState(() => new LogBuffer());

  const sync = useCallback(async () => {
    let missing = true;
    while (missing) {
      buffer.beginSync();
      const snapshot = await readLog({ after: 0 });
      if (!snapshot) return; // error says why, and a lost connection syncs again when it is back
      missing = buffer.addSnapshot(snapshot);
      onChange?.();
    }
  }, [buffer, readLog, onChange]);

  host.useHostEvent("automata.log.lines", (batch) => {
    if (buffer.addLines(batch)) void sync();
    else onChange?.();
  });

  // The status is a new object for every connection, so this also runs when one drops and returns between renders.
  useEffect(() => {
    if (connection.state === "open") void sync();
  }, [connection, sync]);

  return { buffer, error: connection.state === "open" ? error : undefined, retry: () => void sync() };
}

export interface RunLogLines extends Omit<SyncedLog, "buffer"> {
  readonly rows: readonly RunLogRow[];
  /** Tell it when the person scrolls up to read, and when they are back at the newest line. */
  readonly setReading: (reading: boolean) => void;
}

/** useSyncedLog as rows to draw. */
export function useRunLog(): RunLogLines {
  const [rows, setRows] = useState<readonly RunLogRow[]>([]);
  const frame = useRef(0);
  const held = useRef<LogBuffer>(undefined);

  // Once per frame, however fast lines come. The browser reports a scroll just before the frame's callbacks, so
  // drawing right here lets LogView see that the person scrolled up before new lines would pull it back down.
  const show = useCallback(() => {
    if (frame.current !== 0) return;
    frame.current = requestAnimationFrame(() => {
      frame.current = 0;
      flushSync(() => {
        setRows(held.current?.rows ?? []);
      });
    });
  }, []);
  const { buffer, error, retry } = useSyncedLog(show);

  useEffect(() => {
    held.current = buffer;
    return () => {
      cancelAnimationFrame(frame.current);
      frame.current = 0;
    };
  }, [buffer]);

  const setReading = useCallback(
    (reading: boolean) => {
      buffer.setReading(reading);
      show();
    },
    [buffer, show],
  );

  return { rows, error, retry, setReading };
}
