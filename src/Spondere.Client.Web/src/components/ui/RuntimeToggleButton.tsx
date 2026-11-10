import { Power, PowerOff } from "lucide-react";
import { useEffect, useRef, useState } from "react";
import { IconButton } from "./IconButton";
import { Modal } from "./Modal";
import { useHubs } from "../../connection/HubContext";
import { useHasRuntime } from "../../queries/useRuntimeStreams";
import { useStreamStatus } from "../../queries/useStreamStatus";
import type { RuntimeProvisionReport } from "../../types/projections";

interface RuntimeToggleButtonProps {
  streamId: string;
}

// How long a failed toggle explains itself. The message is a transient report of
// what the last click did, not a standing condition - the runtime's state is
// already carried by the glyph, so the text goes away on its own.
const ERROR_VISIBLE_MS = 5000;

// Power toggle for one stream's runtime: off creates the runtime, on releases
// it. Doubles as the indicator - a stream with no runtime shows a dimmed power
// glyph, a live one shows it lit.
//
// Releasing a runtime whose run is in flight abandons that run, so the toggle
// asks first and offers waiting for the run to end instead. Waiting is the
// default: abandoning work is the choice the user should make deliberately.
export function RuntimeToggleButton({ streamId }: RuntimeToggleButtonProps) {
  const { run, stream } = useHubs();
  const hasRuntime = useHasRuntime(streamId);
  const runStatus = useStreamStatus(streamId);
  const [confirmDispose, setConfirmDispose] = useState(false);
  const [awaitingRunEnd, setAwaitingRunEnd] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const disposeRef = useRef<() => Promise<void>>(async () => {});

  // The message is transient: it clears itself after ERROR_VISIBLE_MS, and a new
  // failure replaces it and restarts the clock. Every path that sets an error
  // goes through here, so no path can leave one standing.
  useEffect(() => {
    if (error === null) return;
    const timer = window.setTimeout(() => setError(null), ERROR_VISIBLE_MS);
    return () => window.clearTimeout(timer);
  }, [error]);

  const dispose = async () => {
    const result = await run.invoke<RuntimeProvisionReport>("DisposeRuntime", streamId);
    setConfirmDispose(false);
    if (result.provisionStatus === "Failed") setError(result.error ?? "Could not release the runtime.");
  };

  disposeRef.current = dispose;

  // A stop request returns before the run unwinds, so the release waits for the
  // run to report an end. Any status but Running means the run is no longer in
  // flight. The release goes through a ref so the effect does not re-fire when
  // the callback's identity changes on re-render.
  useEffect(() => {
    if (!awaitingRunEnd) return;
    if (runStatus === "Running") return;

    setAwaitingRunEnd(false);
    void disposeRef.current();
  }, [awaitingRunEnd, runStatus]);

  const handleToggle = async () => {
    setError(null);

    if (!hasRuntime) {
      const result = await run.invoke<RuntimeProvisionReport>("CreateRuntime", streamId);
      if (result.provisionStatus === "Failed") setError(result.error ?? "Could not create the runtime.");
      return;
    }

    const midRun = await run.invoke<boolean>("HasActiveRun", streamId);
    if (midRun) {
      setConfirmDispose(true);
      return;
    }

    await dispose();
  };

  // Stop the run, then release. The stop is a request: the run unwinds through
  // its abort path, which emits the run's abort event, so the tape records what
  // happened instead of the run vanishing.
  const handleStopAndDispose = async () => {
    // StopRun is per-stream, so it rides the stream hub; runtime lifecycle rides
    // the run hub.
    // The stop is a request, not a wait: the hub method returns before the run
    // has unwound. The run's abort then arrives as a status push, and the
    // release follows from the effect watching for it, so the runtime is never
    // disposed under a run that is still finishing.
    await stream.invoke("StopRun", streamId);
    setConfirmDispose(false);
    setAwaitingRunEnd(true);
  };

  return (
    <>
      <IconButton
        icon={Power}
        hoverIcon={hasRuntime ? PowerOff : Power}
        tooltip={hasRuntime ? "Release runtime" : "Create runtime"}
        className={`runtime-toggle ${hasRuntime ? "runtime-toggle--on" : "runtime-toggle--off"}`}
        onClick={() => void handleToggle()}
        size={20}
        iconSize={13}
      />
      {error !== null && <span className="runtime-toggle-error">{error}</span>}
      <Modal
        open={confirmDispose}
        onClose={() => setConfirmDispose(false)}
        title="Release runtime"
        message="This stream is mid run. Releasing its runtime abandons the run. Stop the run first, or release now and lose the run."
        buttons={[
          { label: "Cancel", onClick: () => setConfirmDispose(false) },
          { label: "Stop run, then release", tone: "primary", onClick: () => void handleStopAndDispose() },
          { label: "Release now", tone: "danger", onClick: () => void dispose() },
        ]}
        wide
      />
    </>
  );
}
