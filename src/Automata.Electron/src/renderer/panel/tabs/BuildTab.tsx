import { EmptyState } from "@mindattic/electron-react";

/** The Build tab. Its collections, tasks and steps come with AUT-T127. */
export function BuildTab() {
  return (
    <div id="view-build">
      <EmptyState compact title="Collections" description="Your collections, tasks and steps appear here." />
    </div>
  );
}
