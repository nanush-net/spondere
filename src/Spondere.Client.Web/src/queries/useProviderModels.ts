import { useMutation } from "@tanstack/react-query";
import { useHubs } from "../connection/HubContext";
import type { ModelListResultDto } from "../types/pools";

// Asks the host to probe a provider's model list for the model-entry fetch
// button. A mutation, not a query: it is triggered explicitly by the user, has
// no cached state worth keeping, and each click is one probe. The credential
// never reaches the browser - the host probes with it server-side (or on the
// local host, for a local provider) and returns only ids.
export function useFetchProviderModels() {
  const { pool } = useHubs();

  return useMutation<ModelListResultDto, Error, string>({
    mutationFn: (qualifiedProviderRef: string) =>
      pool.invoke<ModelListResultDto>("ListProviderModels", qualifiedProviderRef),
  });
}
