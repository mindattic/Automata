import { useEffect, useRef, useState, type KeyboardEvent, type MouseEvent } from "react";
import { EmbeddedBrowser, Splitter, type EmbeddedBrowserHandle } from "@mindattic/electron-react";
import { TARGET_BROWSER } from "../../targetView";
import { host } from "../host";
import { announce } from "../panel/announce";
import { Panel } from "../panel/Panel";
import { webAddress } from "../panel/Toolbar";
import { useSidebarWidth } from "./useSidebarWidth";
import "./panel.css";

/** The sidebar's width in pixels, as MainWindow.xaml's SidebarColumn. */
const SIDEBAR_MIN = 340;
const SIDEBAR_MAX = 720;

const ADDRESS_BAR = "target-address";

/** The Automata window (MainWindow.xaml): the sidebar, a splitter, and the page the tasks act on. */
export function PanelPage() {
  const [sidebarWidth, setSidebarWidth] = useSidebarWidth();
  const splitRef = useRef<HTMLDivElement>(null);
  const [splitWidth, setSplitWidth] = useState(0);
  const target = useRef<EmbeddedBrowserHandle>(null);
  const lockReason = host.useHostState("automata.run")?.lockReason ?? undefined;
  const { call: writeLog } = host.useHostCall("automata.log.write");

  useEffect(() => {
    const element = splitRef.current;
    if (!element) return;
    const observer = new ResizeObserver(([entry]) => {
      // Zero while another page (About) shows.
      if (entry && entry.contentRect.width > 0) setSplitWidth(entry.contentRect.width);
    });
    observer.observe(element);
    return () => {
      observer.disconnect();
    };
  }, []);

  const warn = (reason: string) => {
    announce(reason);
    void writeLog({ line: `⚠ ${reason}` });
  };

  const openAddress = (typed: string) => {
    const url = webAddress(typed);
    if (lockReason !== undefined) {
      warn(lockReason);
    } else if (url === undefined) {
      warn(`'${typed.trim()}' was not opened — only http and https addresses are.`);
    } else if (!target.current) {
      warn("The browser pane isn't ready yet.");
    } else {
      void writeLog({ line: `Navigating to ${url}` });
      target.current.navigate(url).catch((error: unknown) => {
        warn(`The page was not opened — ${error instanceof Error ? error.message : String(error)}`);
      });
    }
  };

  // The locked address bar shows the reason itself, but tells nobody that something was refused.
  const logRefusal = (element: EventTarget) => {
    if (lockReason !== undefined && element instanceof Element && element.closest(`#${ADDRESS_BAR}`)) {
      void writeLog({ line: `⚠ ${lockReason}` });
    }
  };
  const onClick = (event: MouseEvent) => {
    if (event.target instanceof Element && event.target.closest("button")) logRefusal(event.target);
  };
  const onKeyDown = (event: KeyboardEvent) => {
    if (event.key !== "Enter" || event.repeat || event.nativeEvent.isComposing) return;
    if (event.target instanceof HTMLInputElement && event.target.value.trim() !== "") logRefusal(event.target);
  };

  const percent = (px: number) => Math.min(100, (px / splitWidth) * 100);

  return (
    <div ref={splitRef} className="automata-window">
      {splitWidth > 0 && sidebarWidth !== undefined && (
        <Splitter
          size={percent(sidebarWidth)}
          min={percent(SIDEBAR_MIN)}
          max={percent(SIDEBAR_MAX)}
          collapsible={false}
          handleLabel="Sidebar width"
          onSizeChange={(size) => {
            setSidebarWidth(Math.round((size / 100) * splitWidth));
          }}
        >
          <Panel onOpenAddress={openAddress} />
          <EmbeddedBrowser
            handle={target}
            name={TARGET_BROWSER}
            label="Target page"
            addressBarId={ADDRESS_BAR}
            pageId="target-page"
            lockedReason={lockReason}
            onClick={onClick}
            onKeyDown={onKeyDown}
          />
        </Splitter>
      )}
    </div>
  );
}
