import { useEffect, useState } from 'react';
import { Button } from '../ui/Button';
import { useUpdateInstanceDescription } from '../../queries/useUpdateInstanceDescription';

interface InstanceDescriptionSectionProps {
  instanceId: string;
  description: string | null | undefined;
}

// The instance's descriptive text, edited separately from its profile. The
// description says what the instance is for; the profile says how it runs. They
// save independently, so editing one never touches the other.
export function InstanceDescriptionSection({
  instanceId,
  description,
}: InstanceDescriptionSectionProps) {
  const updateDescription = useUpdateInstanceDescription();
  const [draft, setDraft] = useState(description ?? '');

  // Follow the stored value when it changes underneath (a save landing, or a
  // refresh), but never clobber text the user is mid-way through typing.
  useEffect(() => {
    setDraft(description ?? '');
  }, [description]);

  const stored = description ?? '';
  const dirty = draft !== stored;

  const handleSave = () => {
    const trimmed = draft.trim();
    updateDescription.mutate({
      instanceId,
      description: trimmed.length === 0 ? null : trimmed,
    });
  };

  const handleReset = () => setDraft(stored);

  return (
    <section className="instance-description">
      <header className="instance-description-header">
        <span className="instance-description-title">Description</span>
        <div className="instance-description-actions">
          {dirty && (
            <Button size="s" variant="ghost" onClick={handleReset}>
              Reset
            </Button>
          )}
          <Button
            size="s"
            variant="solid"
            tone="primary"
            onClick={handleSave}
            disabled={!dirty || updateDescription.isPending}
          >
            {updateDescription.isPending ? 'Saving…' : 'Save description'}
          </Button>
        </div>
      </header>

      <textarea
        className="instance-description-input"
        value={draft}
        rows={3}
        placeholder="What is this instance for?"
        onChange={(event) => setDraft(event.target.value)}
      />
    </section>
  );
}
