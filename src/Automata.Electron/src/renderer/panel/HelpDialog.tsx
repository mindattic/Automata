import { Modal } from "@mindattic/electron-react";
import type { DialogProps } from "./SettingsDialog";

/** settings.js's help text. */
const HELP: readonly { readonly title: string; readonly keys: readonly (readonly [string, string])[] }[] = [
  {
    title: "Tree — moving around",
    keys: [
      ["Up / Down", "previous / next row"],
      ["Right / Left", "expand / collapse, or move in / out"],
      ["Home / End", "first / last row"],
      ["Enter or Space", "select the row"],
      ["Shift+F10", "row actions menu"],
      ["any letter", "jump to the next row starting with it"],
    ],
  },
  {
    title: "Rearranging — no dragging needed",
    keys: [
      ["Alt+Up / Alt+Down", "move a step up / down"],
      ["Alt+Right", "nest a step under the one above it"],
      ["Alt+Left", "un-nest a step out to its parent level"],
      ["Ctrl+Shift+M", "move a task to another collection"],
    ],
  },
  {
    title: "Dialogs",
    keys: [
      ["Escape", "close"],
      ["Tab", "cycles inside the dialog only"],
    ],
  },
  {
    title: "Mouse shortcuts",
    keys: [
      ["Hover the gap between two steps", "insert one there"],
      ["Drag a row", "reorder steps, or drop a task on another collection"],
    ],
  },
];

export function HelpDialog({ open, onClose }: DialogProps) {
  return (
    <Modal open={open} onClose={onClose} title="Help & keyboard shortcuts">
      {HELP.map(({ title, keys }) => (
        <section key={title} className="automata-help">
          <h3>{title}</h3>
          <dl>
            {keys.map(([key, does]) => (
              <div key={key}>
                <dt>{key}</dt>
                <dd>{does}</dd>
              </div>
            ))}
          </dl>
        </section>
      ))}
    </Modal>
  );
}
