import { FileText } from "lucide-react";
import { Chip } from "../ui/Chip";

// A static chip naming a file by name only - the label used for file parts of
// a message and for attachments waiting on send confirmation.
export function FileNameChip({ name }: { name: string }) {
  return (
    <Chip className="chip--inline">
      <span className="chip-header">
        <FileText size={14} aria-hidden="true" />
        <span className="chip-header-content">{name}</span>
      </span>
    </Chip>
  );
}
