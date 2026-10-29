import { useCallback, useEffect, useRef } from 'react';
import type { Model } from 'flexlayout-react';
import { useHubs } from '../connection/HubContext';

// Debounce window for the pane arrangement save. The inner model's change
// callback fires per drag frame, so the write follows the gesture rather than
// every step of it.
const PANE_LAYOUT_SAVE_DEBOUNCE_MS = 500;

// Saves a stream's pane arrangement to its entity. The model is serialized whole
// and sent as an opaque string: its keys are camelCase and the entity's
// serializer renames every key it sees.
//
// Returns a callback for the viewport's onModelChange. A timer left pending on
// unmount is cleared, so a closed viewport does not write for a model nothing
// renders any more.
export function useSavePaneLayout(streamId: string): (model: Model) => void {
  const { stream } = useHubs();
  const timerRef = useRef<number | null>(null);

  useEffect(() => {
    return () => {
      if (timerRef.current !== null) window.clearTimeout(timerRef.current);
    };
  }, []);

  return useCallback(
    (model: Model) => {
      if (timerRef.current !== null) window.clearTimeout(timerRef.current);
      timerRef.current = window.setTimeout(() => {
        timerRef.current = null;
        void stream.invoke('UpdateStreamPaneLayout', streamId, JSON.stringify(model.toJson()));
      }, PANE_LAYOUT_SAVE_DEBOUNCE_MS);
    },
    [stream, streamId],
  );
}
