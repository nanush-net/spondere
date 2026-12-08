import { Tooltip } from "../ui/Tooltip";
import { Badge } from "../ui/Badge";
import { CollapsibleCard } from "../ui/CollapsibleCard";
import { FieldWidget, isPoolOnly } from "../config/FieldWidget";
import { humanizeName } from "../../lib/humanize";
import { SurfaceToggle } from "./SurfaceToggle";
import type { GraphEdge, NodeConfig } from "../../types/graph";
import type { TypeDefinitionDto } from "../../types/config";
import type { PortDescriptorDto } from "../../types/editor";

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

// One graph-author edit to a node's config. Surface starts clean (drops any
// fixed value); unsurface drops the surfacing flag and the value; fix stores a
// value on an unsurfaced input; default stores a value on a surfaced input.
// Ports and value fields share these: the choice is the same one, and only the
// route the value takes to the node differs.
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
      writeValue(values, port, edit.value);
      break;
    case "default":
      writeValue(values, port, edit.value);
      break;
  }

  const surfacedInputs = [...surfaced];
  const empty = surfacedInputs.length === 0 && Object.keys(values).length === 0;
  return empty ? null : { surfacedInputs, values };
}

// Writes one value, or drops the key when the author cleared the field. A widget
// emits undefined for a cleared input, and an undefined must not be stored: JSON
// has no undefined, so the key would vanish on the way to the server anyway while
// the graph carried a value the resolver reads as present. Dropping the key here
// makes the cleared state the same in the graph, on the wire, and in the resolver.
function writeValue(values: Record<string, unknown>, port: string, value: unknown): void {
  if (value === undefined) delete values[port];
  else values[port] = value;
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
  showValue: boolean;
  // Nothing pinned on the node (and no value arriving by edge). The node's
  // declared default, when one exists, is what actually applies.
  unset: boolean;
  // The node declares a default for this port, so an unset port still delivers a value.
  hasDefault: boolean;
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
// surfaces, and a graph-only type is out of every profile's reach, so the author
// has none either.
function isAuthorSurfaced(typeDefinition: TypeDefinitionDto | null): boolean {
  if (!typeDefinition) return false;
  return (
    !typeDefinition.supportsPool &&
    typeDefinition.supportsEmbedded &&
    !typeDefinition.isGraphOnly
  );
}

// Derives every fact the row needs. Pure: same inputs, same view.
export function derivePortView(
  port: PortDescriptorDto,
  nodeId: string,
  config: NodeConfig | null,
  edges: GraphEdge[],
  defaults: Record<string, unknown>,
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
  const hasDefault =
    Object.prototype.hasOwnProperty.call(defaults, port.name) && defaults[port.name] !== undefined;
  const showValue = typeDefinition != null && valueKind != null && !connected && !isPoolOnly(typeDefinition);
  // Nothing pinned on the node; only meaningful when the author could pin one.
  const unset = showValue && !hasValue;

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
    // The value field shows whenever the input can carry a value and is not
    // wired on the canvas. A connected input takes its value from the edge, an
    // unregistered type has no widget to render, and a pool-only input is not a
    // graph value at all - its reference is completed by pool validation, so it
    // belongs to the instance profile and the config page.
    showValue,
    unset,
    hasDefault,
  };
}

// The badge cluster: value kind, connected, convergence - each optional except
// convergence. Uses the shared Badge primitive.
function PortBadges({ view }: { view: PortView }) {
  const { port, valueKind, kindMeaning, connected, unset, hasDefault } = view;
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
      {unset && (
        <Badge
          tone={hasDefault ? "detail" : "warning"}
          tooltip={
            hasDefault
              ? "No value pinned on the node; the node's declared default applies until a value is wired or pinned."
              : "Nothing wired or pinned here, and the node declares no default: the node receives no value unless a profile supplies one through a surfaced input."
          }
        >
          unset
        </Badge>
      )}
      {unset && !hasDefault && (
        <Badge tone="detail" tooltip="The node declares no default for this input.">
          no default
        </Badge>
      )}
      <Badge tone="detail" tooltip={CONVERGENCE_MEANING[port.convergence] ?? port.convergence}>
        {port.convergence}
      </Badge>
    </div>
  );
}

interface PortRowProps {
  view: PortView;
  applyEdit: (edit: ConfigEdit) => void;
}

// One input port - a foldout. The header (label + badges) is always visible;
// the body holds the notes, the surfacing control, and the value editor.
// A widget with two modes carries its own toggle, so the row has no edit button:
// the markdown member toggles itself, and every other control is always editable.
export function PortRow({ view, applyEdit }: PortRowProps) {
  const { port, state, showValue } = view;

  return (
    <CollapsibleCard
      title={
        <Tooltip content={port.typeName} side="right">
          <span>
            {humanizeName(port.name)}
            {port.required && <span className="node-inspector__required"> *</span>}
          </span>
        </Tooltip>
      }
      headerTrailing={
        <>
          {/* Reading order across the header: name, then the surfacing choice,
              then the port's state badges at the right edge. The surfacing control
              sits outside the fold trigger, so a checkbox click does not also
              collapse the card. */}
          {view.canToggle && (
            <SurfaceToggle
              checked={view.state === "Surfaced"}
              onChange={(checked) => applyEdit({ kind: checked ? "surface" : "unsurface" })}
            />
          )}

          <PortBadges view={view} />
        </>
      }
    >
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

      {port.typeDefinition && showValue && (
        <FieldWidget
          typeDefinition={port.typeDefinition}
          typeName={port.typeName}
          value={view.value}
          onChange={(next) =>
            applyEdit(
              state === "Surfaced" || state === "AutoSurfaced"
                ? { kind: "default", value: next }
                : { kind: "fix", value: next },
            )
          }
        />
      )}
    </CollapsibleCard>
  );
}
