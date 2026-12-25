import { Button } from "@mindattic/electron-react";
import { LogView } from "@mindattic/electron-react/rich";
import { useRunLog } from "./useRunLog";

/** panel.html's Log. It follows the newest line until the person scrolls up, and again once they are back down. */
export function RunLog() {
  const { rows, error, retry, setReading } = useRunLog();

  return (
    <section className="automata-log" aria-labelledby="log-title">
      <h2 id="log-title">Log</h2>
      {error && (
        <div role="alert">
          <p>The earlier log lines could not be loaded: {error.message}</p>
          <Button onClick={retry}>Try again</Button>
        </div>
      )}
      <LogView
        id="log"
        className="automata-log__lines"
        label="Run log"
        rows={rows}
        formatTime={String}
        showSource={false}
        emptyText="Nothing logged yet."
        onFollowChange={(following) => {
          setReading(!following);
        }}
      />
    </section>
  );
}
