import { EmptyState } from "@mindattic/electron-react";
import { host } from "../host";

export function HomePage() {
  const tree = host.useHostState("automata.collections");
  const count = tree?.collections.length ?? 0;
  return (
    <EmptyState
      title="Automata"
      description={tree ? `${count.toLocaleString()} ${count === 1 ? "collection" : "collections"}` : "Connecting to the backend..."}
    />
  );
}
