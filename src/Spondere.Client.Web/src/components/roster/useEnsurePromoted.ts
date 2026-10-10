import { useCallback } from "react";
import type { HubConnection } from "@microsoft/signalr";
import type { Promoted, Instance } from "../../types/wire";

// Ensure a promoted entry exists for the instance. Returns the existing
// promoted entry or creates one on demand. Used by both roster rows
// (promoted always set - passthrough) and catalog rows (creates on demand).
export function useEnsurePromoted(
  promoted: Promoted | null,
  instance: Instance | null | undefined,
  roster: HubConnection,
) {
  return useCallback(async (): Promise<Promoted> => {
    if (promoted) return promoted;
    if (!instance) {
      throw new Error("useEnsurePromoted: no instance to create a promoted entry from");
    }
    return await roster.invoke<Promoted>(
      "CreatePromoted",
      instance.id,
      instance.name ?? "Unnamed instance",
    );
  }, [promoted, instance, roster]);
}
