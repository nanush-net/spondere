import { useState } from 'react';
import { Button } from '../ui/Button';

interface InlineAddFormProps {
  title: string;
  label: string;
  placeholder: string;
  submitLabel: string;
  // Called with the trimmed value. A rejected create throws, and the reason it
  // threw is shown under the field: the form stays open with the draft in place,
  // because a create that closes silently reads as a button that did nothing.
  onSubmit: (value: string) => Promise<void>;
  onClose: () => void;
}

// A one-field add form, opened in the list where the new item will appear.
//
// It is a card, not a modal: the item it creates is one line of the same list, so
// the form that creates it belongs in that list rather than over the surface. A
// modal for a single name costs a backdrop, a focus trap, and a round trip of the
// eye to a different layer.
export function InlineAddForm({
  title,
  label,
  placeholder,
  submitLabel,
  onSubmit,
  onClose,
}: InlineAddFormProps) {
  const [draft, setDraft] = useState('');
  const [submitting, setSubmitting] = useState(false);
  const [failure, setFailure] = useState<string | null>(null);

  const canSubmit = draft.trim().length > 0 && !submitting;

  const submit = async () => {
    if (!canSubmit) return;

    setSubmitting(true);
    setFailure(null);

    try {
      await onSubmit(draft.trim());
      onClose();
    } catch (error) {
      setFailure(error instanceof Error ? error.message : 'The write was rejected.');
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <div className="project-add-form">
      <span className="project-add-form-title">{title}</span>

      <label className="project-add-form-field">
        <span className="project-add-form-label">{label}</span>
        <input
          className="project-add-form-input"
          value={draft}
          placeholder={placeholder}
          autoFocus
          onChange={(event) => setDraft(event.target.value)}
          onKeyDown={(event) => {
            if (event.key === 'Enter') void submit();
            if (event.key === 'Escape') onClose();
          }}
        />
      </label>

      <div className="project-add-form-actions">
        <Button
          size="s"
          variant="solid"
          tone="primary"
          onClick={() => void submit()}
          disabled={!canSubmit}
        >
          {submitLabel}
        </Button>
        <Button size="s" variant="ghost" onClick={onClose}>
          Cancel
        </Button>
        {failure !== null && <span className="project-add-form-error">{failure}</span>}
      </div>
    </div>
  );
}
