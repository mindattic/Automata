import { useCallback, useEffect, useRef, useState } from "react";
import { host } from "../host";

const SAVE_DELAY_MS = 400;

/** The sidebar's width as the settings hold it, saved once a resize rests. Undefined until the settings are here. */
export function useSidebarWidth(): readonly [number | undefined, (width: number) => void] {
  const saved = host.useHostState("automata.settings")?.sidebarWidth;
  const { call: saveLayout } = host.useHostCall("automata.settings.saveLayout");
  const [chosen, setChosen] = useState<number>();
  const unsaved = useRef<{ readonly timer: ReturnType<typeof setTimeout>; readonly width: number }>(undefined);

  const flush = useCallback(() => {
    if (!unsaved.current) return;
    clearTimeout(unsaved.current.timer);
    void saveLayout({ sidebarWidth: unsaved.current.width });
    unsaved.current = undefined;
  }, [saveLayout]);

  const resize = useCallback(
    (width: number) => {
      setChosen(width);
      if (unsaved.current) clearTimeout(unsaved.current.timer);
      unsaved.current = { timer: setTimeout(flush, SAVE_DELAY_MS), width };
    },
    [flush],
  );

  useEffect(() => {
    window.addEventListener("pagehide", flush);
    return () => {
      window.removeEventListener("pagehide", flush);
      flush();
    };
  }, [flush]);

  return [chosen ?? saved, resize];
}
