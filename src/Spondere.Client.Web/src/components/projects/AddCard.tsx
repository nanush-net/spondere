import { Plus } from 'lucide-react';

interface AddCardProps {
  label: string;
  onClick: () => void;
}

// The add affordance at the top of a section's items: where the new item will
// appear, framed and dashed so it reads as an add rather than as an existing row.
//
// It sits in the body with the items rather than in the section's header, because
// what it makes is one of them - and a header that carried it left the action
// looking like a property of the section instead of an addition to its list.
export function AddCard({ label, onClick }: AddCardProps) {
  return (
    <button type="button" className="project-add" onClick={onClick}>
      <Plus size={13} />
      <span className="project-add-label">{label}</span>
    </button>
  );
}
