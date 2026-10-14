import * as Collapsible from "@radix-ui/react-collapsible";
import { Tooltip } from "../ui/Tooltip";
import { Badge } from "../ui/Badge";
import { ChevronRight } from "lucide-react";
import { FieldWidget, hasEditToggle } from "../config/FieldWidget";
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

// How an input port reads in the inspector (step 10). Connected inputs are
// wired on the canvas; auto-surfaced types carry their own surfacing (L3,
// D-GE-015); the rest are graph-author L2 choices (D-GE-011, D-GE-018). A port
// whose type is not registered cannot be classified - shown read-only (matches
// the extractor, which reports it as an issue and skips it).
type PortState =
  | "Connected"
  | "Unregistered"
  | "AutoSurfaced"
  | "Surfaced"
  | "Fixed"
  | "NotSurfaced";

// The type's value kind, from its two booleans: a pool-backed reference, a
// free-form input, or both.
type ValueKind = "pool" | "input" | "pool/input";

// Value-kind badges, driven by the type's two booleans. This is what the two
// flags actually mean to an author.
const VALUE_KIND_MEANING: Record<ValueKind, string> = {
  pool: "Pool-backed - the value is a reference to an entry in a pool.",
  input: "Free-form input - the value is entered directly.",
  "pool/input": "Both - the value can come from a pool or be entered directly.",
};

// Convergence semantics (D-GE-040): how an input fires when several producers
// feed it. Descriptor metadata - read-only in the inspector.
const CONVERGENCE_MEANING: Record<string, string> = {
  And: "AND (default) - fires once after all connected producers have delivered.",
  Or: "OR - fires on the first arrival, once per batch of arrivals.",
};

// One L2 edit to a node's config. Surface starts clean (drops any fixed value);
// fix drops the surfacing flag and stores the value; default stores a value on
// an already-surfaced input; unsurface clears both.
export type ConfigEdit =
  | { kind: "surface" }
  | { kind: "unsurface" }
  | { kind: "fix"; value: unknown }
  | { kind: "default"; value: unknown };

// Applies an L2 edit, returning null when the config would be empty so the
// graph stays clean (no NodeConfig with nothing in it).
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
  isFreeForm: boolean;
  fixing: boolean;
  valueKind: ValueKind | null;
  kindMeaning: string;
  canToggle: boolean;
  value: unknown;
  editingThis: boolean;
  editingValue: boolean;
}

// The value kind from the type's two booleans. Null when neither is set, and
// for an unregistered type (no flags to read).
function valueKindOf(typeDefinition: TypeDefinitionDto | null): ValueKind | null {
  if (!typeDefinition) return null;
  const { supportsPool, supportsFreeForm } = typeDefinition;
  if (supportsPool && supportsFreeForm) return "pool/input";
  if (supportsPool) return "pool";
  if (supportsFreeForm) return "input";
  return null;
}

function kindMeaningOf(valueKind: ValueKind | null): string {
  return valueKind ? VALUE_KIND_MEANING[valueKind] : "";
}

// The port's state, in precedence order: a connection wins, then an
// unregistered type, then auto-surfacing, then the author's L2 choice.
function portStateOf(facts: {
  connected: boolean;
  registered: boolean;
  isAuto: boolean;
  surfaced: boolean;
  hasValue: boolean;
}): PortState {
  if (facts.connected) return "Connected";
  if (!facts.registered) return "Unregistered";
  if (facts.isAuto) return "AutoSurfaced";
  if (facts.surfaced) return "Surfaced";
  if (facts.hasValue) return "Fixed";
  return "NotSurfaced";
}

// Whether config can provide a value for this type: a pool reference, a
// free-form value, or both (D-GE-057). Neither means the type is port-only
// (a runtime payload) - it stays a canvas port and is never surfaced, so the
// inspector offers no surfacing controls for it.
function configProvideable(typeDefinition: TypeDefinitionDto | null): boolean {
  if (!typeDefinition) return false;
  return typeDefinition.supportsPool || typeDefinition.supportsFreeForm;
}

// Derives every fact the row needs. Pure: same inputs, same view. `editingThis`
// and `fixing` are the row's local edit state, passed in so the derivation
// stays free of the pane's state hooks.
export function derivePortView(
  port: PortDescriptorDto,
  nodeId: string,
  config: NodeConfig | null,
  edges: GraphEdge[],
  editingThis: boolean,
  fixing: boolean,
): PortView {
  const connected = edges.some((e) => e.targetNodeId === nodeId && e.targetPort === port.name);
  const typeDefinition = port.typeDefinition;
  const surfaced = config?.surfacedInputs.includes(port.name) ?? false;
  const hasValue = config != null && Object.prototype.hasOwnProperty.call(config.values, port.name);

  // Surfacing (Auto vs Authored) and defaultability (free-form vs pool) are
  // separate axes (D-GE-019): a type that is both auto-surfaced and free-form
  // holds a graph default and is editable here.
  const isAuto = typeDefinition?.surfacing === "Auto";
  const isFreeForm = typeDefinition?.supportsFreeForm === true;

  const state = portStateOf({
    connected,
    registered: typeDefinition != null,
    isAuto,
    surfaced,
    hasValue,
  });
  const valueKind = valueKindOf(typeDefinition);

  return {
    port,
    state,
    connected,
    isFreeForm,
    fixing,
    valueKind,
    kindMeaning: kindMeaningOf(valueKind),
    // The L2 surface toggle applies only to authored, unconnected,
    // config-provideable inputs.
    canToggle: configProvideable(typeDefinition) && !isAuto && !connected,
    value: config?.values[port.name],
    editingThis,
    editingValue:
      (state === "AutoSurfaced" && isFreeForm) ||
      state === "Fixed" ||
      state === "Surfaced" ||
      (state === "NotSurfaced" && fixing),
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
  onSurface: () => void;
  onStartFix: () => void;
  onToggleEdit: () => void;
}

// The L2 edit affordances. Renders nothing when the port has no editable
// choice (connected, auto-surfaced, or an unregistered type).
function PortControls({ view, applyEdit, onSurface, onStartFix, onToggleEdit }: PortControlsProps) {
  const { port, state, canToggle, editingValue, editingThis, fixing } = view;
  const showEditToggle = editingValue && hasEditToggle(port.typeDefinition);
  if (!(canToggle || showEditToggle)) return null;

  return (
    <div className="node-inspector__port-controls">
      {canToggle && state === "Surfaced" && (
        <button
          type="button"
          className="node-inspector__toggle"
          onClick={() => applyEdit({ kind: "unsurface" })}
        >
          Unsurface
        </button>
      )}
      {canToggle && state !== "Surfaced" && (
        <button type="button" className="node-inspector__toggle" onClick={onSurface}>
          Surface to config
        </button>
      )}
      {canToggle && state === "Fixed" && (
        <button
          type="button"
          className="node-inspector__remove"
          onClick={() => applyEdit({ kind: "unsurface" })}
        >
          Remove
        </button>
      )}
      {canToggle && state === "NotSurfaced" && !fixing && (
        <button type="button" className="node-inspector__toggle" onClick={onStartFix}>
          Set fixed value
        </button>
      )}
      {showEditToggle && (
        <button type="button" className="node-inspector__edit" onClick={onToggleEdit}>
          {editingThis ? "Done" : "Edit"}
        </button>
      )}
    </div>
  );
}

interface PortRowProps {
  view: PortView;
  applyEdit: (edit: ConfigEdit) => void;
  onSurface: () => void;
  onStartFix: () => void;
  onToggleEdit: () => void;
}

// One input port - a foldout. The header (label + badges) is always visible;
// the body holds the notes, controls, and value editor.
export function PortRow({ view, applyEdit, onSurface, onStartFix, onToggleEdit }: PortRowProps) {
  const { port, state, isFreeForm, editingValue, editingThis } = view;

  return (
    <Collapsible.Root className="node-inspector__port" defaultOpen>
      <Collapsible.Trigger className="node-inspector__port-head">
        <ChevronRight className="node-inspector__port-caret" size={12} />
        <Tooltip content={port.typeName} side="right">
          <span className="node-inspector__port-name">
            {humanizeName(port.name)}
            {port.required && <span className="node-inspector__required"> *</span>}
          </span>
        </Tooltip>
        <PortBadges view={view} />
      </Collapsible.Trigger>

      <Collapsible.Content className="node-inspector__port-body">
        {/* Pool-backed auto types have no default - configured in settings.
            Types that also support free-form hold a graph default and are
            editable here. */}
        {state === "AutoSurfaced" && !isFreeForm && (
          <span className="node-inspector__note">Configured in settings</span>
        )}
        {state === "Unregistered" && (
          <span className="node-inspector__note">Type is not registered</span>
        )}

        <PortControls
          view={view}
          applyEdit={applyEdit}
          onSurface={onSurface}
          onStartFix={onStartFix}
          onToggleEdit={onToggleEdit}
        />

        {port.typeDefinition && editingValue && (
          <FieldWidget
            typeDefinition={port.typeDefinition}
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
