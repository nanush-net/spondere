import { Check, Copy } from "lucide-react";
import { useEffect, useRef, useState } from "react";
import { Tooltip } from "../ui/Tooltip";
import { Button } from "../ui/Button";
import { copyText } from "../../lib/clipboard";

interface StreamIdButtonProps {
  streamId: string;
}

// How long the check glyph lingers after a successful copy.
const COPIED_VISIBLE_MS = 1200;
// The header shows only a short prefix; the full id is what lands on the clipboard.
const DISPLAY_LENGTH = 6;

// Header affordance for the stream's id: the truncated id on a ghost button;
// clicking copies the full id. The glyph swaps to a check briefly to confirm.
export function StreamIdButton({ streamId }: StreamIdButtonProps) {
  const [copied, setCopied] = useState(false);
  const copyTimer = useRef<number | null>(null);

  // Clear the pending "copied" reset on unmount.
  useEffect(() => {
    return () => {
      if (copyTimer.current !== null) window.clearTimeout(copyTimer.current);
    };
  }, []);

  const handleClick = async () => {
    if (!(await copyText(streamId))) return;
    setCopied(true);
    if (copyTimer.current !== null) window.clearTimeout(copyTimer.current);
    copyTimer.current = window.setTimeout(() => setCopied(false), COPIED_VISIBLE_MS);
  };

  return (
    <Tooltip content="Copy stream ID" side="bottom">
      <Button
        variant="ghost"
        size="s"
        tone="neutral"
        icon={copied ? Check : Copy}
        onClick={() => void handleClick()}
      >
        {streamId.slice(0, DISPLAY_LENGTH)}
      </Button>
    </Tooltip>
  );
}
