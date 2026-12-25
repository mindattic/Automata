import { useMemo, useState } from "react";
import { Tabs, type TabsItem } from "@mindattic/electron-react";
import { host } from "../host";
import { announce, Announcements } from "./announce";
import { RunLog } from "./RunLog";
import { NOTHING, SelectionContext, type Selection } from "./selection";
import { BuildTab } from "./tabs/BuildTab";
import { DataTab } from "./tabs/DataTab";
import { RunsTab } from "./tabs/RunsTab";
import { ScheduleTab } from "./tabs/ScheduleTab";
import { Toolbar, type ToolbarProps } from "./Toolbar";
import { useRunAnnouncements } from "./useRunAnnouncements";

const TABS: readonly TabsItem[] = [
  { key: "build", id: "tab-build", label: "Build", content: <BuildTab /> },
  { key: "schedule", id: "tab-schedule", label: "Schedule", content: <ScheduleTab /> },
  { key: "data", id: "tab-data", label: "Data", content: <DataTab /> },
  { key: "runs", id: "tab-runs", label: "Runs", content: <RunsTab /> },
];

/** The sidebar (panel.html): the toolbar, the four views and the log. */
export function Panel(props: ToolbarProps) {
  const [tab, setTab] = useState("build");
  const [selected, setSelected] = useState(NOTHING);
  const collections = host.useHostState("automata.collections")?.collections;
  const recording = host.useHostState("automata.recording")?.active ?? false;
  const { call: refreshSchedule } = host.useHostCall("automata.schedule.refresh");
  const { call: refreshDatasets } = host.useHostCall("automata.datasets.refresh");
  const { call: refreshRuns } = host.useHostCall("automata.runs.refresh");
  useRunAnnouncements();

  const selection = useMemo<Selection>(() => {
    const collection = collections?.find(({ id }) => id === selected.collectionId);
    if (!collection) return NOTHING;
    if (!collection.tasks.some(({ id }) => id === selected.taskId)) return { ...NOTHING, collectionId: collection.id };
    return selected;
  }, [collections, selected]);
  const context = useMemo(() => ({ selection, select: setSelected }), [selection]);

  // A recording's steps show on Build.
  const [wasRecording, setWasRecording] = useState(recording);
  if (recording !== wasRecording) {
    setWasRecording(recording);
    if (recording) setTab("build");
  }

  host.useHostEvent("automata.run.taskStarted", ({ collectionId, taskId }) => {
    setTab("build");
    setSelected({ collectionId, taskId, stepId: null });
    const task = collections?.flatMap(({ tasks }) => tasks).find(({ id }) => id === taskId);
    if (task) announce(`Running task ${task.name}.`);
  });

  const onTab = (key: string) => {
    setTab(key);
    // The runner writes all three while this window is open.
    if (key === "schedule") void refreshSchedule({});
    if (key === "data") void refreshDatasets({});
    if (key === "runs") void refreshRuns({});
  };

  return (
    <SelectionContext value={context}>
      <div className="automata-panel">
        <Toolbar {...props} />
        <Announcements />
        <Tabs
          className="automata-views"
          label="Views"
          keepMounted
          items={TABS}
          selectedKey={tab}
          onSelectedKeyChange={onTab}
        />
        <RunLog />
      </div>
    </SelectionContext>
  );
}
