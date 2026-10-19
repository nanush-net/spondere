import { useEffect, useRef, useState } from 'react';
import { Search, X } from 'lucide-react';
import { Badge } from '../ui/Badge';
import { cx } from '../../lib/cx';

// One row in the autocomplete. Two kinds, because a search over instances is
// also a search over the archetypes they are built from: picking an archetype
// scopes the table, picking an instance fills its name in.
export type SearchSuggestion =
  | { kind: 'archetype'; id: string; name: string; instanceCount: number }
  | { kind: 'instance'; id: string; name: string; archetypeName: string | null };

interface InstanceSearchBarProps {
  value: string;
  onChange: (next: string) => void;
  suggestions: SearchSuggestion[];
  onSelectSuggestion: (suggestion: SearchSuggestion) => void;
  // The archetypes the surface is scoped to. Each rides inside the field as a
  // removable tag, so scoping and searching are one control rather than two
  // separate bands above the table.
  filters: { id: string; name: string }[];
  onRemoveFilter: (archetypeId: string) => void;
}

// The instances search bar: a text field for the rows, and the archetypes the
// surface is scoped to as tags inside the field. A filter is not a banner - it
// is part of what you searched for - so removing a tag widens the result set the
// same way editing the text does.
//
// Typing opens an autocomplete over both matches: archetypes first (fewer, and
// decisive - picking one scopes everything), then instances, each carrying its
// archetype badge so two instances of the same name stay distinguishable.
export function InstanceSearchBar({
  value,
  onChange,
  suggestions,
  onSelectSuggestion,
  filters,
  onRemoveFilter,
}: InstanceSearchBarProps) {
  const [open, setOpen] = useState(false);
  const [activeIndex, setActiveIndex] = useState(-1);
  const rootRef = useRef<HTMLDivElement>(null);

  const archetypeSuggestions = suggestions.filter((s) => s.kind === 'archetype');
  const instanceSuggestions = suggestions.filter((s) => s.kind === 'instance');
  const showList = open && value.trim().length > 0 && suggestions.length > 0;

  // A click anywhere outside the field closes the list. mousedown rather than
  // click, so the list closes before a click behind it lands on something else.
  useEffect(() => {
    if (!showList) return;

    const onPointerDown = (event: MouseEvent) => {
      if (!rootRef.current?.contains(event.target as Node)) setOpen(false);
    };

    document.addEventListener('mousedown', onPointerDown);
    return () => document.removeEventListener('mousedown', onPointerDown);
  }, [showList]);

  // The list changes shape as the query narrows, so a stale index would point at
  // a row that no longer exists. Reset it whenever the query moves.
  useEffect(() => {
    setActiveIndex(-1);
  }, [value]);

  const handleKeyDown = (event: React.KeyboardEvent<HTMLInputElement>) => {
    if (event.key === 'Escape') {
      if (showList) setOpen(false);
      else onChange('');
      return;
    }

    if (!showList) return;

    if (event.key === 'ArrowDown') {
      event.preventDefault();
      setActiveIndex((current) => (current + 1) % suggestions.length);
      return;
    }

    if (event.key === 'ArrowUp') {
      event.preventDefault();
      setActiveIndex((current) => (current <= 0 ? suggestions.length - 1 : current - 1));
      return;
    }

    if (event.key === 'Enter' && activeIndex >= 0) {
      event.preventDefault();
      onSelectSuggestion(suggestions[activeIndex]);
      setOpen(false);
    }
  };

  // The flat index of a suggestion, so one running count drives the keyboard
  // cursor across both groups.
  const renderSuggestion = (suggestion: SearchSuggestion) => {
    const index = suggestions.indexOf(suggestion);

    return (
      <li key={`${suggestion.kind}-${suggestion.id}`} role="option" aria-selected={index === activeIndex}>
        <button
          className={cx('search-suggestion', index === activeIndex && 'search-suggestion--active')}
          // mousedown, not click: the input's blur would otherwise close the
          // list before the click landed.
          onMouseDown={(event) => {
            event.preventDefault();
            onSelectSuggestion(suggestion);
            setOpen(false);
          }}
          onMouseEnter={() => setActiveIndex(index)}
        >
          {suggestion.kind === 'archetype' ? (
            <>
              <Badge tone="info" shape="tag" className="search-suggestion-tag">
                {suggestion.name}
              </Badge>
              <span className="search-suggestion-meta">
                {suggestion.instanceCount}{' '}
                {suggestion.instanceCount === 1 ? 'instance' : 'instances'}
              </span>
            </>
          ) : (
            <>
              <span className="search-suggestion-name">{suggestion.name}</span>
              {suggestion.archetypeName && (
                <Badge tone="info" shape="tag" className="search-suggestion-tag search-suggestion-tag--trailing">
                  {suggestion.archetypeName}
                </Badge>
              )}
            </>
          )}
        </button>
      </li>
    );
  };

  return (
    <div className="search-bar-root" ref={rootRef}>
      <div className="search-bar">
        <Search size={13} className="search-bar-icon" aria-hidden="true" />

        {filters.map((filter) => (
          <span className="search-bar-tag" key={filter.id}>
            <span className="search-bar-tag-label">Archetype</span>
            <span className="search-bar-tag-value">{filter.name}</span>
            <button
              className="search-bar-tag-clear"
              onClick={() => onRemoveFilter(filter.id)}
              aria-label={`Remove the ${filter.name} filter`}
            >
              <X size={10} />
            </button>
          </span>
        ))}

        <input
          className="search-bar-input"
          value={value}
          placeholder={
            filters.length > 0 ? 'Search within these' : 'Search instances and archetypes'
          }
          onChange={(event) => {
            onChange(event.target.value);
            setOpen(true);
          }}
          onFocus={() => setOpen(true)}
          onKeyDown={handleKeyDown}
          role="combobox"
          aria-expanded={showList}
          aria-autocomplete="list"
          aria-controls="instance-search-suggestions"
        />

        {value.length > 0 && (
          <button
            className="search-bar-clear"
            onClick={() => {
              onChange('');
              setOpen(false);
            }}
            aria-label="Clear the search"
          >
            <X size={11} />
          </button>
        )}
      </div>

      {showList && (
        <ul className="search-suggestions" id="instance-search-suggestions" role="listbox">
          {archetypeSuggestions.length > 0 && (
            <>
              <li className="search-suggestions-group" role="presentation">
                Archetypes
              </li>
              {archetypeSuggestions.map(renderSuggestion)}
            </>
          )}
          {instanceSuggestions.length > 0 && (
            <>
              <li className="search-suggestions-group" role="presentation">
                Instances
              </li>
              {instanceSuggestions.map(renderSuggestion)}
            </>
          )}
        </ul>
      )}
    </div>
  );
}
