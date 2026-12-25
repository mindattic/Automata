import { useState, type KeyboardEvent, type MouseEvent, type SyntheticEvent } from "react";
import { Button, IconButton, normalizeAddress, Textbox } from "@mindattic/electron-react";
import { host } from "../host";
import { HelpDialog } from "./HelpDialog";
import { useSelection } from "./selection";
import { SettingsDialog } from "./SettingsDialog";
import { useErrorToast } from "./useErrorToast";

/** Segoe Fluent Icons glyphs. */
const GLYPH = {
  record: "\uE7C8",
  stop: "\uE71A",
  resume: "\uE768",
  cancel: "\uE711",
  settings: "\uE713",
  help: "\uE897",
} as const;

export interface ToolbarProps {
  /** Opens what was typed in the target page, or has the log say why not. */
  readonly onOpenAddress: (typed: string) => void;
}

/** One press does one thing: a held Enter key and the second click of a double click do nothing. */
const oncePerPress = {
  onKeyDownCapture: (event: KeyboardEvent) => {
    if (event.repeat && event.key === "Enter") event.preventDefault();
  },
  onClickCapture: (event: MouseEvent) => {
    if (event.detail > 1) event.stopPropagation();
  },
};

/** panel.html's header: what can be pressed follows the run and the recording as the host tells them (render.js). */
export function Toolbar({ onOpenAddress }: ToolbarProps) {
  const connected = host.useConnectionState().state === "open";
  const run = host.useHostState("automata.run");
  const recording = host.useHostState("automata.recording")?.active;
  const known = connected && run !== undefined && recording !== undefined;
  const { selection } = useSelection();
  const [dialog, setDialog] = useState<"settings" | "help">();

  const record = host.useHostCall("automata.recording.start");
  const stop = host.useHostCall("automata.recording.stop");
  const resume = host.useHostCall("automata.run.continue");
  const cancel = host.useHostCall("automata.ai.cancel");
  useErrorToast(record.error, "The recording didn't start.");
  useErrorToast(stop.error, "The recording didn't stop.");
  useErrorToast(resume.error, "The run didn't continue.");
  useErrorToast(cancel.error, "The run wasn't cancelled.");

  const close = () => {
    setDialog(undefined);
  };

  return (
    <header className="automata-header" {...oncePerPress}>
      <div className="automata-row">
        <h1>Automata</h1>
        <IconButton
          id="btn-help"
          icon={GLYPH.help}
          label="Help and keyboard shortcuts"
          onClick={() => {
            setDialog("help");
          }}
        />
      </div>
      <div className="automata-buttons">
        <Button
          id="btn-record"
          icon={GLYPH.record}
          title="Record your actions in the browser pane into steps"
          disabled={!known || recording || run.running}
          busy={record.loading}
          onClick={() => void record.call({})}
        >
          Record
        </Button>
        <Button
          id="btn-stop"
          icon={GLYPH.stop}
          title="Stop recording and save the captured steps"
          disabled={!known || !recording}
          busy={stop.loading}
          // With a task selected, the recording appends to it; otherwise a new task is created.
          onClick={() => void stop.call({ taskId: selection.taskId, collectionId: selection.collectionId, name: null })}
        >
          Stop
        </Button>
        <Button
          id="btn-continue"
          icon={GLYPH.resume}
          title="Resume a run paused by a wait-for-user step"
          // Not while recording at a gap: the next step would be performed, and recorded.
          disabled={!known || run.pausedStepId === null || recording}
          busy={resume.loading}
          onClick={() => void resume.call({})}
        >
          Continue
        </Button>
        <Button
          id="btn-cancel-run"
          icon={GLYPH.cancel}
          title="Cancel the current run"
          disabled={!known || !run.running}
          busy={cancel.loading}
          onClick={() => void cancel.call({})}
        >
          Cancel
        </Button>
        <Button
          id="btn-settings"
          icon={GLYPH.settings}
          title="LLM provider, API keys, and appearance"
          onClick={() => {
            setDialog("settings");
          }}
        >
          Settings
        </Button>
      </div>
      <OpenAddress onOpenAddress={onOpenAddress} />
      <SettingsDialog open={dialog === "settings"} onClose={close} />
      <HelpDialog open={dialog === "help"} onClose={close} />
    </header>
  );
}

function OpenAddress({ onOpenAddress }: ToolbarProps) {
  const [address, setAddress] = useState("");
  const [refused, setRefused] = useState(false);
  const open = (event: SyntheticEvent) => {
    event.preventDefault();
    if (address.trim() === "") return;
    setRefused(webAddress(address) === undefined);
    onOpenAddress(address);
  };
  return (
    <form className="automata-row" onSubmit={open}>
      <Textbox
        id="url"
        type="text"
        inputMode="url"
        autoComplete="off"
        spellCheck={false}
        placeholder="https://www.google.com"
        aria-label="Address to open in the browser pane"
        fieldClassName="automata-row__fill"
        invalid={refused}
        value={address}
        onValueChange={(next) => {
          setAddress(next);
          setRefused(false);
        }}
      />
      <Button id="go" type="submit">
        Go
      </Button>
    </form>
  );
}

/** The http(s) address typed text means, or undefined when it means another kind. */
export function webAddress(typed: string): string | undefined {
  const url = URL.parse(normalizeAddress(typed) ?? "");
  return url?.protocol === "http:" || url?.protocol === "https:" ? url.href : undefined;
}
