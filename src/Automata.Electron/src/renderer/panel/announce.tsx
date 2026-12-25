import { useEffect, useState } from "react";
import { VisuallyHidden } from "@mindattic/electron-react";

const COALESCE_MS = 250;

let pending: string[] = [];
let timer: ReturnType<typeof setTimeout> | undefined;
let show: ((text: string) => void) | undefined;

/** Has a screen reader say `message`, together with whatever else is announced within a moment of it (core.js). */
export function announce(message: string): void {
  if (!pending.includes(message)) pending.push(message);
  timer ??= setTimeout(() => {
    timer = undefined;
    show?.(pending.join(" "));
    pending = [];
  }, COALESCE_MS);
}

/** The polite live region `announce` speaks through. Mount it once. */
export function Announcements() {
  const [{ text, count }, setSaid] = useState({ text: "", count: 0 });
  useEffect(() => {
    show = (next) => {
      setSaid((said) => ({ text: next, count: said.count + 1 }));
    };
    return () => {
      show = undefined;
    };
  }, []);
  return (
    <VisuallyHidden>
      <div id="sr-status" role="status" aria-live="polite" aria-atomic="true">
        {/* New each time, or the same words twice in a row would be said once. */}
        <span key={count}>{text}</span>
      </div>
    </VisuallyHidden>
  );
}
