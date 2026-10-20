import * as Collapsible from "@radix-ui/react-collapsible";
import { Tooltip } from "../ui/Tooltip";
import { Badge } from "../ui/Badge";
import { ChevronRight } from "lucide-react";
import { FieldWidget, hasEditToggle, isPoolOnly } from "../config/FieldWidget";
import { humanizeName } from "../config/fieldLabels";
import type {
  GraphEdge,
  NodeConfig,
  PortDescriptorDto,
  TypeDefinitionDto,
} from "../../types/wire";

// One input port row of the node inspector, plus the pure derivation and the
// small pieces it renders from (badges, controls). Split out of NodeInspector
// so the pane shell stays about layout and this file stays about a single
// port's state and its editing affordances.

// How an input port reads in the inspector. Connected inputs are
// wired on the canvas; pool-backed types surface unconditionally; the rest are
// graph-author choices. A port whose type is not registered cannot be
// classified - shown read-only (matches the extractor, which reports it as an
// issue and skips it).
type PortState =
  | "Connected"
  | "Unregistered"
  | "AutoSurfaced"
  | "Surfaced"
  | "Fixed"
  | "NotSurfaced";

// The type's value kind, from its two booleans: a pool-backed reference, an
// embedded input, or both.
type ValueKind = "pool" | "input" | "pool/input";

// Value-kind badges, driven by the type's two booleans. This is what the two
// flags actually mean to an author.
const VALUE_KIND_MEANING: Record<ValueKind, string> = {
  pool: "Pool-backed - the value is a reference to an entry in a pool.",
  input: "Embedded input - the value is entered directly.",
  "pool/input": "Both - the value can come from a pool or be entered directly.",
};

// Convergence semantics: how an input fires when several producers
// feed it. Descriptor metadata - read-only in the inspector.
const CONVERGENCE_MEANING: Record<string, string> = {
  And: "AND (default) - fires once after all connected producers have delivered.",
  Or: "OR - fires on the first arrival, once per batch of arrivals.",
};

// The surfacing checkbox's explanation, shown on hover beside its label.
const SURFACE_HINT = "Surface input to instance config profile";

// One graph-author edit to a node's config. Surface starts clean (drops any
// fixed value); unsurface drops the surfacing flag and the value; fix stores a
// value on an unsurfaced input; default stores a value on a surfaced input.
export type ConfigEdit =
  | { kind: "surface" }
  | { kind: "unsurface" }
  | { kind: "fix"; value: unknown }
  | { kind: "default"; value: unknown };

// Applies a graph-author edit, returning null when the config would be empty
// so the graph stays clean (no NodeConfig with nothing in it).
export function editConfig(
  current: NodeConfig | null,
  port: string,
  edit: ConfigEdit,
): NodeConfig | null {
  const surfaced = new Set(current?.surfacedInputs ?? []);
  const values: Record<string, unknown> = { ...(current?.values ?? {}) };

  switch (edit.kind) {
    case "surface":
      surfaced.add(port);
      delete values[port];
      break;
    case "unsurface":
      surfaced.delete(port);
      delete values[port];
      break;
    case "fix":
      surfaced.delete(port);
      values[port] = edit.value;
      break;
    case "default":
      values[port] = edit.value;
      break;
  }

  const surfacedInputs = [...surfaced];
  const empty = surfacedInputs.length === 0 && Object.keys(values).length === 0;
  return empty ? null : { surfacedInputs, values };
}

// Everything one port row needs, derived once from the graph + type + edit
// state. Pure data - the row renders from this and nothing else.
export interface PortView {
  port: PortDescriptorDto;
  state: PortState;
  connected: boolean;
  isEmbedded: boolean;
  valueKind: ValueKind | null;
  kindMeaning: string;
  canToggle: boolean;
  value: unknown;
  editingThis: boolean;
  showValue: boolean;
}

// The value kind from the type's two booleans. Null when neither is set, and
// for an unregistered type (no flags to read).
function valueKindOf(typeDefinition: TypeDefinitionDto | null): ValueKind | null {
  if (!typeDefinition) return null;
  const { supportsPool, supportsEmbedded } = typeDefinition;
  if (supportsPool && supportsEmbedded) return "pool/input";
  if (supportsPool) return "pool";
  if (supportsEmbedded) return "input";
  return null;
}

function kindMeaningOf(valueKind: ValueKind | null): string {
  return valueKind ? VALUE_KIND_MEANING[valueKind] : "";
}

// The port's state, in precedence order: a connection wins, then an
// unregistered type, then a type that surfaces itself, then the author's
// choice.
function portStateOf(facts: {
  connected: boolean;
  registered: boolean;
  selfSurfaced: boolean;
  surfaced: boolean;
  hasValue: boolean;
}): PortState {
  if (facts.connected) return "Connected";
  if (!facts.registered) return "Unregistered";
  if (facts.selfSurfaced) return "AutoSurfaced";
  if (facts.surfaced) return "Surfaced";
  if (facts.hasValue) return "Fixed";
  return "NotSurfaced";
}

// Whether the graph author decides this type's surfacing. A pool type always
// surfaces, so the author has no choice; a type with neither value kind never
// surfaces, so the author has none either.
function isAuthorSurfaced(typeDefinition: TypeDefinitionDto | null): boolean {
  if (!typeDefinition) return false;
  return !typeDefinition.supportsPool && typeDefinition.supportsEmbedded;
}

// Derives every fact the row needs. Pure: same inputs, same view. `editingThis`
// is the row's local edit state, passed in so the derivation stays free of the
// pane's state hooks.
export function derivePortView(
  port: PortDescriptorDto,
  nodeId: string,
  config: NodeConfig | null,
  edges: GraphEdge[],
  defaults: Record<string, unknown>,
  editingThis: boolean,
): PortView {
  const connected = edges.some((e) => e.targetNodeId === nodeId && e.targetPort === port.name);
  const typeDefinition = port.typeDefinition;
  const surfaced = config?.surfacedInputs.includes(port.name) ?? false;
  const hasValue = config != null && Object.prototype.hasOwnProperty.call(config.values, port.name);

  // Surfacing and defaultability are two axes read from the same two flags: a
  // pool type surfaces itself and holds no author value, an embedded type leaves
  // both to the author.
  const selfSurfaced = typeDefinition?.supportsPool === true;
  const isEmbedded = typeDefinition?.supportsEmbedded === true;

  const state = portStateOf({
    connected,
    registered: typeDefinition != null,
    selfSurfaced,
    surfaced,
    hasValue,
  });
  const valueKind = valueKindOf(typeDefinition);

  return {
    port,
    state,
    connected,
    isEmbedded,
    valueKind,
    kindMeaning: kindMeaningOf(valueKind),
    // The surfacing checkbox applies only to an embedded, unconnected input: the
    // author decides whether it surfaces. A pool input always surfaces, so it
    // has no choice to offer.
    canToggle: isAuthorSurfaced(typeDefinition) && !connected,
    // The graph value, falling back to the node default. An unset input shows
    // the value it inherits, so the author sees what the node would use.
    value: hasValue ? config?.values[port.name] : defaults[port.name],
    editingThis,
    // The value field shows whenever the input can carry a value and is not
    // wired on the canvas. A connected input takes its value from the edge, an
    // unregistered type has no widget to render, and a pool-only input is not a
    // graph value at all - its reference is completed by pool validation, so it
    // belongs to the instance profile and the config page.
    showValue: typeDefinition != null && valueKind != null && !connected && !isPoolOnly(typeDefinition),
  };
}

// The badge cluster: value kind, connected, convergence - each optional except
// convergence. Uses the shared Badge primitive.
function PortBadges({ view }: { view: PortView }) {
  const { port, valueKind, kindMeaning, connected } = view;
  return (
    <div className="node-inspector__badges">
      {valueKind && (
        <Badge tone="info" tooltip={kindMeaning}>
          {valueKind}
        </Badge>
      )}
      {connected && (
        <Badge
          tone="primary"
          tooltip="Wired on the canvas - the value comes from the connected output."
        >
          connected
        </Badge>
      )}
      <Badge tone="detail" tooltip={CONVERGENCE_MEANING[port.convergence] ?? port.convergence}>
        {port.convergence}
      </Badge>
    </div>
  );
}

interface PortControlsProps {
  view: PortView;
  applyEdit: (edit: ConfigEdit) => void;
  onToggleEdit: () => void;
}

// The graph-author edit affordance for a value that can be edited in place.
// The surfacing control lives in the port header, not here. Renders nothing
// when the port has no editable value.
function PortControls({ view, onToggleEdit }: PortControlsProps) {
  const { port, editingThis } = view;
  const showEditToggle = hasEditToggle(port.typeDefinition);
  if (!showEditToggle) return null;

  return (
    <div className="node-inspector__port-controls">
      <button type="button" className="node-inspector__edit" onClick={onToggleEdit}>
        {editingThis ? "Done" : "Edit"}
      </button>
    </div>
  );
}

interface PortRowProps {
  view: PortView;
  applyEdit: (edit: ConfigEdit) => void;
  onToggleEdit: () => void;
}

// One input port - a foldout. The header (label + badges) is always visible;
// the body holds the notes, the surfacing control, and the value editor.
export function PortRow({ view, applyEdit, onToggleEdit }: PortRowProps) {
  const { port, state, editingThis, showValue } = view;

  return (
    <Collapsible.Root className="node-inspector__port" defaultOpen>
      {/* The header row holds the foldout trigger and, beside it, the surfacing
          control. The control sits outside the trigger: it is a checkbox, and a
          click on it must not also collapse the port. */}
      <div className="node-inspector__port-head-row">
        <Collapsible.Trigger className="node-inspector__port-head">
          <ChevronRight className="node-inspector__port-caret" size={13} />
          <Tooltip content={port.typeName} side="right">
            <span className="node-inspector__port-name">
              {humanizeName(port.name)}
              {port.required && <span className="node-inspector__required"> *</span>}
            </span>
          </Tooltip>
        </Collapsible.Trigger>

        {/* Reading order across the header: name, then the surfacing choice,
            then the port's state badges at the right edge. */}
        {view.canToggle && (
          <Tooltip content={SURFACE_HINT} side="top">
            <label className="node-inspector__surface-toggle">
              <input
                type="checkbox"
                checked={view.state === "Surfaced"}
                onChange={(event) =>
                  applyEdit({ kind: event.target.checked ? "surface" : "unsurface" })
                }
              />
              <span>To Config</span>
            </label>
          </Tooltip>
        )}

        <PortBadges view={view} />
      </div>

      <Collapsible.Content className="node-inspector__port-body">
        {state === "Connected" && (
          <span className="node-inspector__note">Value comes from the connected output</span>
        )}
        {state === "Unregistered" && (
          <span className="node-inspector__note">Type is not registered</span>
        )}
        {view.valueKind === "pool" && !view.connected && (
          <span className="node-inspector__note">
            Set in the instance config - this type resolves only through a pool entry
          </span>
        )}

        <PortControls view={view} applyEdit={applyEdit} onToggleEdit={onToggleEdit} />

        {port.typeDefinition && showValue && (
          <FieldWidget
            typeDefinition={port.typeDefinition}
            typeName={port.typeName}
            value={view.value}
            editing={editingThis}
            onChange={(next) =>
              applyEdit(
                state === "Surfaced" || state === "AutoSurfaced"
                  ? { kind: "default", value: next }
                  : { kind: "fix", value: next },
              )
            }
          />
        )}
      </Collapsible.Content>
    </Collapsible.Root>
  );
}
