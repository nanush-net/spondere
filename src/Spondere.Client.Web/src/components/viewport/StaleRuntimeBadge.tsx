import { TriangleAlert } from "lucide-react";
import { useEffect, useRef, useState } from "react";
import { Button } from "../ui/Button";
import { IconButton } from "../ui/IconButton";
import { Tooltip } from "../ui/Tooltip";
import { Modal } from "../ui/Modal";
import { useHubs } from "../../connection/HubContext";
import { useStaleRuntime } from "../../queries/useRuntimeStreams";
import { useStreamStatus, isActiveStatus } from "../../queries/useStreamStatus";
import type { RuntimeProvisionReport } from "../../types/projections";

interface StaleRuntimeBadgeProps {
  streamId: string;
  // The roster renders the glyph only, very small, without a label.
  iconOnly?: boolean;
}

// How long a failed restart explains itself. Same transient-message rule as the
// runtime toggle: the explanation clears itself, it is not a standing state.
const ERROR_VISIBLE_MS = 5000;

// Shown while the stream's runtime was built from an archetype that changed
// since. Restarting rebuilds the runtime from the saved archetype. Restarting
// abandons an in-flight run, so a mid-run click asks first; waiting is the
// default and the abandoning choice is deliberate. Renders nothing while the
// runtime is current, or while there is no runtime to restart.
const TOOLTIP =
  "This runtime was built from an older version of the archetype. Restart it to run the saved one.";

export function StaleRuntimeBadge({ streamId, iconOnly = false }: StaleRuntimeBadgeProps) {
  const { run, stream } = useHubs();
  const stale = useStaleRuntime(streamId);
  const status = useStreamStatus(streamId);
  const [confirmRestart, setConfirmRestart] = useState(false);
  const [awaitingRunEnd, setAwaitingRunEnd] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const restartRef = useRef<() => Promise<void>>(async () => {});

  useEffect(() => {
    if (error === null) return;
    const timer = window.setTimeout(() => setError(null), ERROR_VISIBLE_MS);
    return () => window.clearTimeout(timer);
  }, [error]);

  const restart = async () => {
    setError(null);
    const dispose = await run.invoke<RuntimeProvisionReport>("DisposeRuntime", streamId);
    if (dispose.provisionStatus === "Failed") {
      setError(dispose.error ?? "Could not release the runtime.");
      return;
    }
    const create = await run.invoke<RuntimeProvisionReport>("CreateRuntime", streamId);
    if (create.provisionStatus === "Failed") {
      setError(create.error ?? "Could not rebuild the runtime.");
    }
  };

  restartRef.current = restart;

  // A stop request returns before the run unwinds, so the restart waits for the
  // run to report its end. Any status but an active one means the run is over.
  useEffect(() => {
    if (!awaitingRunEnd) return;
    if (isActiveStatus(status)) return;

    setAwaitingRunEnd(false);
    void restartRef.current();
  }, [awaitingRunEnd, status]);

  const handleClick = async () => {
    setError(null);
    const midRun = await run.invoke<boolean>("HasActiveRun", streamId);
    if (midRun) {
      setConfirmRestart(true);
      return;
    }
    await restart();
  };

  // Stop the run, then restart once it has unwound. The stop is a request: the
  // run aborts through its own path, the status push follows, and the effect
  // above then restarts the runtime.
  const handleStopAndRestart = async () => {
    await stream.invoke("StopRun", streamId);
    setConfirmRestart(false);
    setAwaitingRunEnd(true);
  };

  if (!stale) return null;

  return (
    <span className="stale-runtime-badge-wrap">
      {iconOnly ? (
        <IconButton
          icon={TriangleAlert}
          tone="warning"
          tooltip={TOOLTIP}
          size={16}
          iconSize={10}
          onClick={() => void handleClick()}
          className="stale-runtime-btn"
        />
      ) : (
        <Tooltip content={TOOLTIP} side="bottom">
          <Button
            variant="ghost"
            tone="warning"
            size="s"
            icon={TriangleAlert}
            onClick={() => void handleClick()}
          >
            Restart runtime
          </Button>
        </Tooltip>
      )}
      {error !== null && <span className="runtime-toggle-error">{error}</span>}
      <Modal
        open={confirmRestart}
        onClose={() => setConfirmRestart(false)}
        title="Restart runtime"
        message="This stream is mid run and its runtime is built from an older version of the archetype. Restarting abandons the run but rebuilds the runtime from the saved archetype."
        buttons={[
          { label: "Cancel", onClick: () => setConfirmRestart(false) },
          { label: "Stop run, then restart", tone: "primary", onClick: () => void handleStopAndRestart() },
          { label: "Restart now", tone: "danger", onClick: () => { setConfirmRestart(false); void restart(); } },
        ]}
        wide
      />
    </span>
  );
}
