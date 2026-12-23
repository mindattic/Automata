import { createHostHooks } from "@mindattic/electron-react";
import contract from "../../contract";

/** The contract's typed hooks: host.useHostState, host.useHostCall, host.useHostEvent. */
export const host = createHostHooks(contract);
