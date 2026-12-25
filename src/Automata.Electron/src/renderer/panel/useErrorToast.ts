import { useEffect } from "react";
import { dismissToast, toast } from "@mindattic/electron-react";

/**
 * Shows that a call didn't reach the host, until it is made again. What the host itself refuses or fails at is a line
 * in the log.
 */
export function useErrorToast(error: { readonly message: string } | undefined, what: string): void {
  useEffect(() => {
    if (!error) return;
    const id = `automata-${what}`;
    toast({ id, kind: "error", message: `${what} ${error.message}` });
    return () => {
      dismissToast(id);
    };
  }, [error, what]);
}
