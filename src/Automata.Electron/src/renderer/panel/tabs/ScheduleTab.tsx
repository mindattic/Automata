import { EmptyState } from "@mindattic/electron-react";

/** The Schedule tab. Its entries come with AUT-T133. */
export function ScheduleTab() {
  return (
    <div id="view-schedule">
      <EmptyState
        compact
        title="Schedule"
        description="A schedule runs a collection at a set time, or once another collection has finished."
      />
    </div>
  );
}
