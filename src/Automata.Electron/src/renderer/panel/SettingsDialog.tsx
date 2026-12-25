import { Button, Modal } from "@mindattic/electron-react";
import { host } from "../host";
import { useErrorToast } from "./useErrorToast";

export interface DialogProps {
  readonly open: boolean;
  readonly onClose: () => void;
}

/** The Settings dialog. What it holds besides the way to MindAttic Vault comes with AUT-T136. */
export function SettingsDialog({ open, onClose }: DialogProps) {
  const openVault = host.useHostCall("automata.settings.openVault");
  useErrorToast(openVault.error, "MindAttic Vault didn't open.");
  return (
    <Modal open={open} onClose={onClose} title="Settings">
      <p>
        LLM provider and API keys, theme, border radius and the engine defaults every run inherits are edited in
        MindAttic Vault.
      </p>
      <Button
        id="open-vault"
        title="Open Automata's tab in MindAttic Vault"
        busy={openVault.loading}
        onClick={() => {
          onClose();
          void openVault.call({ setting: null });
        }}
      >
        Open in MindAttic Vault
      </Button>
    </Modal>
  );
}
