import { createContext, useContext, useId, useRef, useState } from "react";
import type { VariableDeclaration } from "../../types/graph";
import {
  VARIABLE_ID_MEMBER,
  VARIABLE_NAME_MEMBER,
  readVariableReference,
  variableReferenceFor,
  type VariableReference,
} from "../../lib/variableReference";

// What a variable node's reference field offers, resolved from the graph it sits
// in. Supplied by the surface that holds the graph; absent outside the graph
// editor, where the control falls back to a plain text field.
export interface VariableOptions {
  // Every variable the graph declares of this node's own type.
  declarations: VariableDeclaration[];
  // True on a writer, which defines a variable, so one is created from what is
  // typed. False on a reader, which can only use a declared variable.
  isWriter: boolean;
  // Declares a variable and returns its minted id.
  createVariable: (name: string) => string;
}

export const VariableOptionsContext = createContext<VariableOptions | null>(null);

interface VariableNameInputProps {
  value: unknown;
  onChange: (value: unknown) => void;
}

// One row of the writer's autocomplete.
interface VariableChoice {
  // The declared variable, or null for the row that creates one from the query.
  declaration: VariableDeclaration | null;
  label: string;
}

// The variable reference control for a node.
//
// A writer defines a variable, so it gets an autocomplete over the graph's
// declarations of its own type, with a row that creates one from what was typed.
// A reader can only use a variable that exists, so it gets a plain select.
//
// Both emit the reference the node stores: the declaration's id, plus the name as
// the node last saw it. The id is what a reader matches a write on, so renaming a
// variable leaves the wiring alone. The name travels with the node because a node
// cannot read the graph's declarations, and it is the name a write records on the
// stream.
export function VariableNameInput({ value, onChange }: VariableNameInputProps) {
  const options = useContext(VariableOptionsContext);
  const reference = readVariableReference(value);

  // No graph in reach: a surface with no declarations to offer. The name is all it
  // can carry, so it degrades to a text field instead of pretending to a list.
  if (!options) {
    return (
      <textarea
        className="text-input"
        rows={3}
        value={reference.name}
        onChange={(event) =>
          onChange(
            event.target.value.length === 0
              ? undefined
              : { [VARIABLE_ID_MEMBER]: "", [VARIABLE_NAME_MEMBER]: event.target.value },
          )
        }
      />
    );
  }

  return options.isWriter ? (
    <VariableAutocomplete options={options} reference={reference} onChange={onChange} />
  ) : (
    <VariableSelect options={options} reference={reference} onChange={onChange} />
  );
}

interface MemberProps {
  options: VariableOptions;
  reference: VariableReference;
  onChange: (value: unknown) => void;
}

// The reader's control: pick one of the declared variables of this node's type.
function VariableSelect({ options, reference, onChange }: MemberProps) {
  // A reference to a declaration that no longer exists is still what the node
  // carries - the author deleted it, and validation reports it. Keeping it in the
  // list means the field shows what is set instead of claiming it is unset.
  const stale =
    reference.variableId.length > 0 &&
    !options.declarations.some((v) => v.variableId === reference.variableId);

  const listed: VariableDeclaration[] = stale
    ? [{ variableId: reference.variableId, name: reference.name, typeName: "", defaultValue: "" }, ...options.declarations]
    : options.declarations;

  const select = (variableId: string) => {
    if (variableId.length === 0) {
      onChange(undefined);
      return;
    }

    const declaration = options.declarations.find((v) => v.variableId === variableId);
    onChange(declaration ? variableReferenceFor(declaration.variableId, declaration.name) : undefined);
  };

  return (
    <select
      className="node-inspector__select"
      value={reference.variableId}
      onChange={(event) => select(event.target.value)}
      aria-label="Variable"
    >
      <option value="">Not set</option>
      {listed.map((declaration) => (
        <option key={declaration.variableId} value={declaration.variableId}>
          {declaration.name}
        </option>
      ))}
    </select>
  );
}

// The writer's control: a text field that filters the declared variables as you
// type, with a row that creates one from the query.
//
// The field always shows what was typed, never the chosen variable's name, because
// a field that swaps its text for a label reads as "nothing happened" while you
// type. The chosen variable shows as a hint under the field instead. Creating is an
// explicit row and never a silent create on blur, so a typo costs a click rather
// than leaving a variable nothing reads.
function VariableAutocomplete({ options, reference, onChange }: MemberProps) {
  const [query, setQuery] = useState("");
  const [open, setOpen] = useState(false);
  const [activeIndex, setActiveIndex] = useState(-1);
  const blurTimer = useRef<ReturnType<typeof setTimeout> | null>(null);
  const listId = `variable-options-${useId().replace(/:/g, "")}`;

  const selected = options.declarations.find((v) => v.variableId === reference.variableId);
  const trimmed = query.trim();

  const matching = options.declarations.filter((v) =>
    v.name.toLowerCase().includes(trimmed.toLowerCase()),
  );
  const choices: VariableChoice[] = matching.map((declaration) => ({
    declaration,
    label: declaration.name,
  }));

  const canCreate =
    trimmed.length > 0 &&
    !options.declarations.some((v) => v.name.toLowerCase() === trimmed.toLowerCase());
  if (canCreate) choices.push({ declaration: null, label: `Create "${trimmed}"` });

  const showList = open && choices.length > 0;

  const choose = (choice: VariableChoice) => {
    if (choice.declaration) {
      onChange(variableReferenceFor(choice.declaration.variableId, choice.declaration.name));
    } else {
      const variableId = options.createVariable(trimmed);
      onChange(variableReferenceFor(variableId, trimmed));
    }

    setQuery("");
    setOpen(false);
    setActiveIndex(-1);
  };

  // The list closes on blur, but only after a click on a row has had its chance:
  // a row's mousedown fires before the field's blur, so a zero-delay timer is
  // enough and the row stays clickable.
  const closeSoon = () => {
    if (blurTimer.current) clearTimeout(blurTimer.current);
    blurTimer.current = setTimeout(() => setOpen(false), 0);
  };

  const handleKeyDown = (event: React.KeyboardEvent<HTMLInputElement>) => {
    if (event.key === "Escape") {
      setOpen(false);
      return;
    }

    if (!showList) return;

    if (event.key === "ArrowDown") {
      event.preventDefault();
      setActiveIndex((current) => (current + 1) % choices.length);
      return;
    }

    if (event.key === "ArrowUp") {
      event.preventDefault();
      setActiveIndex((current) => (current <= 0 ? choices.length - 1 : current - 1));
      return;
    }

    if (event.key === "Enter" && activeIndex >= 0) {
      event.preventDefault();
      choose(choices[activeIndex]);
    }
  };

  return (
    <div className="variable-autocomplete">
      <input
        type="text"
        className="text-input text-input--single"
        value={query}
        placeholder={selected ? selected.name : "Type to find or create a variable"}
        onChange={(event) => {
          setQuery(event.target.value);
          setOpen(true);
          setActiveIndex(-1);
        }}
        onFocus={() => {
          if (blurTimer.current) clearTimeout(blurTimer.current);
          setOpen(true);
        }}
        onBlur={closeSoon}
        onKeyDown={handleKeyDown}
        role="combobox"
        aria-expanded={showList}
        aria-autocomplete="list"
        aria-controls={listId}
      />
      {selected && (
        <div className="variable-autocomplete__hint">
          Using <strong>{selected.name}</strong>
        </div>
      )}
      {showList && (
        <ul className="variable-options" id={listId} role="listbox">
          {choices.map((choice, index) => (
            <li
              key={choice.declaration?.variableId ?? "create"}
              role="option"
              aria-selected={index === activeIndex}
            >
              <button
                type="button"
                className={`variable-option${index === activeIndex ? " variable-option--active" : ""}`}
                // mousedown, not click: the field's blur would close the list first.
                onMouseDown={(event) => {
                  event.preventDefault();
                  choose(choice);
                }}
                onMouseEnter={() => setActiveIndex(index)}
              >
                {choice.label}
              </button>
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}
