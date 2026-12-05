import { ArrowDownAZ, ArrowUpAZ, CalendarArrowDown, CalendarArrowUp } from "lucide-react";
import { IconButton } from "./IconButton";
import { useStreamSort } from "../../store/streamSortStore";

// The order controls for a pane that lists streams: by name, or by the time of
// the stream's last event. Both sidebar panes list the same streams, so the
// controls are one shared primitive rather than a copy per pane.
//
// A click chooses a mode; a click on the active mode flips its direction. Each
// button shows the direction the list currently runs in, and the active mode
// reads pressed.
const BUTTON_SIZE = 20;
const GLYPH_SIZE = 13;

export function StreamSortButtons() {
  const { by, direction, choose } = useStreamSort();
  const ascending = direction === "asc";

  return (
    <>
      <IconButton
        icon={ascending ? ArrowUpAZ : ArrowDownAZ}
        tooltip={`Sort by name (${ascending ? "A-Z" : "Z-A"})`}
        size={BUTTON_SIZE}
        iconSize={GLYPH_SIZE}
        active={by === "name"}
        onClick={() => choose("name")}
      />
      <IconButton
        icon={ascending ? CalendarArrowUp : CalendarArrowDown}
        tooltip={`Sort by date (${ascending ? "oldest first" : "newest first"})`}
        size={BUTTON_SIZE}
        iconSize={GLYPH_SIZE}
        active={by === "date"}
        onClick={() => choose("date")}
      />
    </>
  );
}
