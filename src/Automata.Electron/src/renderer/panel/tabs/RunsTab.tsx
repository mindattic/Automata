import { EmptyState } from "@mindattic/electron-react";

/** The Runs tab. Its history comes with AUT-T134. */
export function RunsTab() {
  return (
    <div id="view-runs">
      <EmptyState
        compact
        title="Runs"
        description="Finished and in-progress runs appear here, including ones that started while this window was closed."
      />
    </div>
  );
}
