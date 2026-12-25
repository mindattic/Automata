import { EmptyState } from "@mindattic/electron-react";

/** The Data tab. Its datasets come with AUT-T134. */
export function DataTab() {
  return (
    <div id="view-data">
      <EmptyState
        compact
        title="Datasets"
        description="A dataset is a CSV or JSON file a task reads rows from, or writes its results to."
      />
    </div>
  );
}
