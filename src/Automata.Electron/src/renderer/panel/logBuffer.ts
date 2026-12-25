import type { EventOf } from "@mindattic/electron-bridge/contract";
import type { LogRow } from "@mindattic/electron-react/rich";
import type contract from "../../../contract";

type LogLines = EventOf<typeof contract, "automata.log.lines">;

/** Lines kept while the newest is in view, as the host keeps. */
const MAX_LINES = 2000;
/** Lines kept while the person reads further up, so what they read doesn't move. */
const MAX_LINES_READING = 20_000;

export interface RunLogRow extends LogRow {
  /** The line as the host wrote it, with its stamp. */
  readonly line: string;
}

/**
 * The host's log with every line once and in order, whatever mix of events and automata.log.read answers brought it.
 * `rows` is a new array after every change. The lines of a host that has ended stay, above those of the next.
 */
export class LogBuffer {
  rows: readonly RunLogRow[] = [];

  private logId: string | undefined;
  /** Number of the last line of `logId` held. */
  private last = 0;
  private reading = false;
  private synced = false;
  private waiting: LogLines[] = [];

  /** Call right before automata.log.read, whose answer covers every line sent until now. Later ones are held for it. */
  beginSync(): void {
    this.synced = false;
    this.waiting = [];
  }

  /** Adds an event's lines, or holds them for the read's answer. Returns true when a read has to be made for them. */
  addLines(batch: LogLines): boolean {
    if (this.synced && batch.logId === this.logId && batch.firstSequence <= this.last + 1) {
      this.merge(batch);
      return false;
    }
    const wasSynced = this.synced;
    this.synced = false;
    this.waiting.push(batch);
    return wasSynced;
  }

  /** Adds a read's answer and the lines held for it. Returns true when another read has to be made. */
  addSnapshot(snapshot: LogLines): boolean {
    this.merge(snapshot);
    this.synced = true;
    const held = this.waiting;
    this.waiting = [];
    let missing = false;
    for (const batch of held) if (this.addLines(batch)) missing = true;
    return missing;
  }

  /** While true, the rows above the newest are kept so that none of them moves. */
  setReading(reading: boolean): void {
    this.reading = reading;
    this.rows = this.trim(this.rows);
  }

  private merge({ logId, firstSequence, lines }: LogLines): void {
    if (logId !== this.logId) {
      this.logId = logId;
      this.last = 0;
    }
    const added: RunLogRow[] = [];
    const missing = firstSequence - this.last - 1;
    if (this.last > 0 && missing > 0 && lines.length > 0) {
      added.push(toRow(logId, firstSequence - 1, `… ${String(missing)} lines were not kept …`));
    }
    lines.forEach((line, index) => {
      if (firstSequence + index > this.last) added.push(toRow(logId, firstSequence + index, line));
    });
    this.last = Math.max(this.last, firstSequence + lines.length - 1);
    if (added.length > 0) this.rows = this.trim([...this.rows, ...added]);
  }

  private trim(rows: readonly RunLogRow[]): readonly RunLogRow[] {
    const max = this.reading ? MAX_LINES_READING : MAX_LINES;
    return rows.length > max ? rows.slice(-max) : rows;
  }
}

/** The host's `[HH:mm:ss]` goes in the time column. The further lines of a message have none. */
function toRow(logId: string, sequence: number, line: string): RunLogRow {
  const stamp = /^\[(\d\d:\d\d:\d\d)\] /.exec(line);
  const message = stamp ? line.slice(stamp[0].length) : line;
  return {
    id: `${logId}:${String(sequence)}`,
    time: stamp?.[1] ?? "",
    level: message.startsWith("⚠") ? "warn" : "info",
    message,
    line,
  };
}
