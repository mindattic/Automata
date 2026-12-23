import { Button, EmptyState } from "@mindattic/electron-react";
import { host } from "../host";

export function HomePage() {
  const status = host.useHostState("app.status");
  const greet = host.useHostCall("app.greet");
  return (
    <EmptyState
      title={greet.data?.text ?? "Automata"}
      description={status ? `Greetings since ${status.startedAt}: ${status.greetings.toLocaleString()}` : "Connecting to the backend..."}
      actions={
        <Button disabled={greet.loading} onClick={() => void greet.call({ name: "Automata" })}>
          Say hello
        </Button>
      }
    />
  );
}
