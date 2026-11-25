import { useEffect, useRef, useState, type PointerEvent as ReactPointerEvent } from "react";
import { X } from "lucide-react";
import { useEditorStore, type EditorDocument } from "../../store/editorStore";
import { useValidationStore } from "../../store/validationStore";
import { useNodeDescriptors } from "../../queries/useNodeDescriptors";
import { useProjections } from "../../queries/useProjections";
import { groupIssuesByNode } from "../../lib/graphTranslate";
import { editorHistory } from "../../lib/editorHistory";
import { Badge } from "../ui/Badge";
import { EditableName } from "../ui/EditableName";
import { IconButton } from "../ui/IconButton";
import { derivePortView, editConfig, PortRow, type ConfigEdit } from "./NodeInspectorPortRow";
import { CollapsibleCard } from "../ui/CollapsibleCard";
import { SurfaceToggle } from "./SurfaceToggle";
import { FieldWidget } from "../config/FieldWidget";
import { LabeledField } from "../config/LabeledField";
import { humanizeName } from "../../lib/humanize";
import { VariableOptionsContext } from "../config/VariableNameInput";
import { CollapsibleSection } from "../ui/CollapsibleSection";
import { VariablePanel, variableOptionsFor } from "./VariablePanel";
import type { NodeConfig } from "../../types/graph";
import type { NodeDescriptorDto, ValidationIssueDto, ValueFieldDto } from "../../types/editor";
import type { ProjectionDto } from "../../types/projections";

const EMPTY_ISSUES: ValidationIssueDto[] = [];

// What a value field's badge means, per surfacing state. A value field is not a
// port, so it has no edge to be wired by: surfacing decides whether a profile may
// override the value, and an unsurfaced field is what the node uses.
const SURFACED_FIELD_MEANING =
  "Surfaced: this value is in the instance config, and the value set here is the default a profile may override.";
const FIXED_FIELD_MEANING =
  "Fixed: the profile cannot set this value, so the node uses the value set here.";
const GRAPH_ONLY_FIELD_MEANING =
  "Fixed on the graph: this value is part of the graph's structure, so no profile carries it or overrides it.";

interface NodeInspectorProps {
  editorKey: string;
  nodeId: string | null; // null -> empty state
  renameFocusToken: number; // increment to enter display-name edit mode
}

// Docked width bounds. The pane drags by its left edge (the resize handle sits
// on the border, so dragging right shrinks and left grows).
//
// The default is sized for the port cards: a header band holds the name, the
// surfacing control, and three badges on one line. At 280px they did not fit and
// the name was the first thing to be squeezed out.
const INSPECTOR_DEFAULT_WIDTH = 380;
const INSPECTOR_MIN_WIDTH = 300;
const INSPECTOR_MAX_WIDTH = 720;

// Node inspector: the archetype authoring surface, docked in the
// editor viewport. Shows the selected node's full input set with its current
// state and lets the author edit display name and surfacing choices. Emits
// intents to the edit store; never mutates the graph directly.
// The per-port row lives in NodeInspectorPortRow.
export function NodeInspector({ editorKey, nodeId, renameFocusToken }: NodeInspectorProps) {
  const editorDoc = useEditorStore((s) => s.editors[editorKey]);
  const { data: descriptors } = useNodeDescriptors();

  const descriptorMap = new Map<string, NodeDescriptorDto>();
  for (const d of descriptors ?? []) descriptorMap.set(d.nodeType, d);

  const node = editorDoc?.nodes.find((n) => n.nodeId === nodeId) ?? null;
  const descriptor = node ? descriptorMap.get(node.nodeType) ?? null : null;
  const edges = editorDoc?.edges ?? [];

  // Validation issues anchored to the selected node (inspector
  // renderer). Derived from the one result set in validationStore.
  const issues = useValidationStore((s) => s.issues[editorKey] ?? EMPTY_ISSUES);
  const nodeIssues = nodeId ? (groupIssuesByNode(issues).get(nodeId) ?? EMPTY_ISSUES) : EMPTY_ISSUES;

  const displayName = node?.displayName ?? null;

  const [width, setWidth] = useState(INSPECTOR_DEFAULT_WIDTH);
  const resizeCleanupRef = useRef<(() => void) | null>(null);

  // Remove any in-flight resize listeners on unmount (tab switch mid-drag).
  useEffect(() => {
    return () => {
      resizeCleanupRef.current?.();
    };
  }, []);

  // Drag the left edge to resize. Width grows as the pointer moves left, so the
  // delta is the negated horizontal travel; clamped to the pane's bounds.
  const startResize = (event: ReactPointerEvent<HTMLDivElement>) => {
    event.preventDefault();
    const startX = event.clientX;
    const startWidth = width;
    const onMove = (move: PointerEvent) => {
      const next = startWidth - (move.clientX - startX);
      setWidth(Math.min(INSPECTOR_MAX_WIDTH, Math.max(INSPECTOR_MIN_WIDTH, next)));
    };
    const onUp = () => {
      window.removeEventListener("pointermove", onMove);
      window.removeEventListener("pointerup", onUp);
      resizeCleanupRef.current = null;
    };
    window.addEventListener("pointermove", onMove);
    window.addEventListener("pointerup", onUp);
    resizeCleanupRef.current = onUp;
  };

  if (!node) {
    return (
      <div className="node-inspector" style={{ width }}>
        <div
          className="node-inspector__resize"
          onPointerDown={startResize}
          role="separator"
          aria-orientation="vertical"
          aria-label="Resize inspector"
        />
        <div className="node-inspector__body">
          <div className="node-inspector__empty">Select a node to inspect.</div>
          {editorDoc && (
            <>
              <VariablePanel
                editorKey={editorKey}
                doc={editorDoc}
                descriptors={descriptors ?? []}
              />
              <AssociationPanel editorKey={editorKey} doc={editorDoc} />
            </>
          )}
        </div>
      </div>
    );
  }

  // One undo unit per rename gesture. Empty reverts to the type name (null).
  const commitName = (next: string) => {
    editorHistory.beginTransaction(editorKey);
    editorHistory.renameNode(editorKey, node.nodeId, next.length === 0 ? null : next);
    editorHistory.commitTransaction(editorKey);
  };

  const config = node.config;
  const applyConfigEdit = (portName: string, edit: ConfigEdit) => {
    editorHistory.beginTransaction(editorKey);
    editorHistory.updateNodeConfig(editorKey, node.nodeId, editConfig(config, portName, edit));
    editorHistory.commitTransaction(editorKey);
  };

  const inputPorts = descriptor?.inputPorts ?? [];
  const valueFields = descriptor?.valueFields ?? [];
  const defaults = descriptor?.defaults ?? {};

  // How the node seeds at run start. Trigger nodes seed by being bound to a
  // projection control, so they carry no badge here. A node with no incoming
  // edges self-seeds when every required input is satisfiable without an edge
  // (a declared default or a value in the config); otherwise it seeds from its
  // connected ports.
  const seedBadge = (() => {
    if (!descriptor || descriptor.isTrigger) return null;
    if (edges.some((e) => e.targetNodeId === node.nodeId)) {
      return {
        label: "port seed",
        tone: "primary" as const,
        tooltip: "Port seed: this node starts when its connected input ports deliver.",
      };
    }
    const configValues = config?.values ?? {};
    const selfSeedable = inputPorts
      .filter((port) => port.required)
      .every(
        (port) =>
          Object.prototype.hasOwnProperty.call(defaults, port.name) ||
          Object.prototype.hasOwnProperty.call(configValues, port.name),
      );
    if (!selfSeedable) return null;
    return {
      label: "self seed",
      tone: "info" as const,
      tooltip:
        "Self seed: this node starts automatically at run start because no input port requires an edge.",
    };
  })();

  // What this node's variable reference offers, or null when the node is not a
  // variable node. Resolved from the editing graph, which is the only place the
  // declarations exist before a save.
  const variableOptions = variableOptionsFor(editorKey, editorDoc, descriptor);

  return (
    <div className="node-inspector" style={{ width }}>
      <div
        className="node-inspector__resize"
        onPointerDown={startResize}
        role="separator"
        aria-orientation="vertical"
        aria-label="Resize inspector"
      />
      <div className="node-inspector__header">
        <EditableName
          value={displayName ?? node.nodeType}
          onCommit={commitName}
          className="node-inspector__name"
          tooltip="Double-click to rename"
          allowEmpty
          editRequestToken={renameFocusToken}
        />
        <div className="node-inspector__meta">
          <span className="node-inspector__type">{node.nodeType}</span>
          {descriptor && <span className="node-inspector__category">{descriptor.category}</span>}
          {seedBadge && (
            <Badge tone={seedBadge.tone} tooltip={seedBadge.tooltip}>
              {seedBadge.label}
            </Badge>
          )}
        </div>
      </div>

      <div className="node-inspector__body">
        {nodeIssues.length > 0 && (
          <div className="node-inspector__issues">
            {nodeIssues.map((issue, index) => (
              <div
                key={`${issue.check}-${issue.key ?? ""}-${index}`}
                className="node-inspector__issue"
              >
                <span className="node-inspector__issue-problem">{issue.problem}</span>
                <span className="node-inspector__issue-resolution">
                  <span className="node-inspector__issue-resolution-label">Solution:</span>{" "}
                  {issue.resolution}
                </span>
              </div>
            ))}
          </div>
        )}
        {!descriptor && <div className="node-inspector__empty">Node type is not registered.</div>}
        {descriptor && inputPorts.length === 0 && valueFields.length === 0 && (
          <div className="node-inspector__empty">This node has no inputs.</div>
        )}

        {inputPorts.map((port) => {
          const view = derivePortView(port, node.nodeId, config, edges, defaults);
          return (
            <PortRow
              key={port.name}
              view={view}
              applyEdit={(edit) => applyConfigEdit(port.name, edit)}
            />
          );
        })}

        {/* The node's own fields sit in one card, not one card each. A field is
            not a port, so a card per field would give a list of headings to values
            that are all the same kind of thing. One card names the group and each
            field carries its own label above its control.
            The card folds like a port card, because it is the same object: a pane
            with several groups should let the author put one away. */}
        {valueFields.length > 0 && (
          <CollapsibleCard title="Node Fields">
            <VariableOptionsContext.Provider value={variableOptions}>
              {valueFields.map((field) => (
                <ValueFieldRow
                  key={field.name}
                  field={field}
                  config={config}
                  applyEdit={(edit) => applyConfigEdit(field.name, edit)}
                />
              ))}
            </VariableOptionsContext.Provider>
          </CollapsibleCard>
        )}
      </div>
    </div>
  );
}

// The archetype's projection association and its control trigger bindings. Shown
// when no node is selected, because these belong to the archetype rather than to
// one node. A binding names the trigger node a projection input control fires.
//
// The node select excludes nodes already bound within the same projection. That
// is prevention, not validation: the engine's binding checks remain authoritative
// and still catch a node bound twice, including through an import. The exclusion
// is local because the check API answers with one issue, not with the set of
// taken nodes.
function AssociationPanel({ editorKey, doc }: { editorKey: string; doc: EditorDocument }) {
  const { data: projections, isLoading: projectionsLoading } = useProjections();
  const { data: descriptors } = useNodeDescriptors();

  const registered = projections ?? [];
  const associated = doc.projections;

  // A projection can be associated only if it is registered; an associated id
  // with no registration is stale and is dropped on the next save by the author.
  const available = registered.filter((p) => !associated.includes(p.id));

  const triggerNodes = doc.nodes.filter(
    (n) => descriptors?.find((d) => d.nodeType === n.nodeType)?.isTrigger === true,
  );

  // Projection id -> the trigger node ids its bindings already take. Used to
  // exclude a taken node from that projection's select.
  const takenByProjection = new Map<string, Set<string>>();
  for (const projection of registered) {
    const taken = new Set<string>();
    for (const control of projection.controls) {
      const binding = doc.controlTriggerBindings.find((b) => b.controlId === control.id);
      if (binding) taken.add(binding.triggerNodeId);
    }
    takenByProjection.set(projection.id, taken);
  }

  const associate = (projectionId: string) => {
    if (!projectionId) return;
    editorHistory.beginTransaction(editorKey);
    useEditorStore.getState().setProjections(editorKey, [...associated, projectionId]);
    editorHistory.commitTransaction(editorKey);
  };

  const disassociate = (projectionId: string) => {
    const projection = registered.find((p) => p.id === projectionId);
    editorHistory.beginTransaction(editorKey);
    useEditorStore.getState().setProjections(
      editorKey,
      associated.filter((id) => id !== projectionId),
    );
    // Dropping the projection drops its bindings: a binding to a projection the
    // archetype no longer uses has nothing to fire.
    for (const control of projection?.controls ?? []) {
      if (doc.controlTriggerBindings.some((b) => b.controlId === control.id)) {
        useEditorStore.getState().clearControlBinding(editorKey, control.id);
      }
    }
    editorHistory.commitTransaction(editorKey);
  };

  const bind = (controlId: string, triggerNodeId: string) => {
    editorHistory.beginTransaction(editorKey);
    if (triggerNodeId.length === 0) {
      useEditorStore.getState().clearControlBinding(editorKey, controlId);
    } else {
      useEditorStore.getState().setControlBinding(editorKey, controlId, triggerNodeId);
    }
    editorHistory.commitTransaction(editorKey);
  };

  return (
    <CollapsibleSection title="Projections">
      <div className="node-inspector__association">
        <select
          className="node-inspector__select node-inspector__select--compact"
          value=""
          disabled={available.length === 0}
          onChange={(event) => associate(event.target.value)}
          aria-label="Associate a projection"
        >
          <option value="">
            {available.length === 0 ? "No projection to add" : "Add projection"}
          </option>
          {available.map((projection) => (
            <option key={projection.id} value={projection.id}>
              {projection.displayName}
            </option>
          ))}
        </select>

        {associated.length === 0 && (
          <div className="node-inspector__empty">No projection associated.</div>
        )}

        {associated.map((projectionId) => {
          const projection = registered.find((p) => p.id === projectionId);
          return (
            <ProjectionBindingCard
              key={projectionId}
              projection={projection}
              projectionId={projectionId}
              loading={projectionsLoading}
              doc={doc}
              triggerNodes={triggerNodes}
              taken={takenByProjection.get(projectionId) ?? new Set<string>()}
              onBind={bind}
              onRemove={() => disassociate(projectionId)}
            />
          );
        })}
      </div>
    </CollapsibleSection>
  );
}

interface ProjectionBindingCardProps {
  projection: ProjectionDto | undefined; // undefined when the id is not registered
  projectionId: string;
  loading: boolean; // the registered set is still being fetched
  doc: EditorDocument;
  triggerNodes: EditorDocument["nodes"];
  taken: Set<string>;
  onBind: (controlId: string, triggerNodeId: string) => void;
  onRemove: () => void;
}

// One associated projection: its controls, each with the trigger node it fires.
function ProjectionBindingCard({
  projection,
  projectionId,
  loading,
  doc,
  triggerNodes,
  taken,
  onBind,
  onRemove,
}: ProjectionBindingCardProps) {
  const label = projection?.displayName ?? projectionId;

  return (
    <div className="node-inspector__projection">
      <div className="node-inspector__projection-head">
        <span className="node-inspector__projection-name">{label}</span>
        <IconButton icon={X} iconSize={12} onClick={onRemove} tooltip="Remove projection" />
      </div>

      {/* An unregistered projection is a real state worth reporting; a set still
          in flight is not. */}
      {!projection && !loading && (
        <div className="node-inspector__note">
          This projection is not registered on this machine.
        </div>
      )}

      {projection?.controls.map((control) => {
        const binding = doc.controlTriggerBindings.find((b) => b.controlId === control.id);
        // A node bound by another control of this projection is not offered; the
        // control's own node stays selectable so the value is visible.
        const takenByOthers = new Set(taken);
        if (binding) takenByOthers.delete(binding.triggerNodeId);
        const selectable = triggerNodes.filter((n) => !takenByOthers.has(n.nodeId));

        return (
          <div className="node-inspector__binding" key={control.id}>
            <div className="node-inspector__binding-head">
              <span className="node-inspector__binding-name">{control.id}</span>
              <span className="node-inspector__binding-kind">
                {control.kind} → {control.payloadTypeName}
              </span>
            </div>
            <select
              className="node-inspector__select"
              value={binding?.triggerNodeId ?? ""}
              onChange={(event) => onBind(control.id, event.target.value)}
              aria-label={`Trigger node for ${control.id}`}
            >
              <option value="">Not bound</option>
              {selectable.map((node) => (
                <option key={node.nodeId} value={node.nodeId}>
                  {node.displayName ?? node.nodeType} - {node.nodeId.slice(-4)}
                </option>
              ))}
            </select>
            {triggerNodes.length === 0 && (
              <div className="node-inspector__note">
                The graph has no trigger node to bind.
              </div>
            )}
          </div>
        );
      })}
    </div>
  );
}

interface ValueFieldRowProps {
  field: ValueFieldDto;
  config: NodeConfig | null;
  applyEdit: (edit: ConfigEdit) => void;
}

// One value field row. Shows the graph value, falling back to the field's own
// default, and writes the graph value on edit. The label sits above the control,
// the same arrangement a port's members use.
//
// Surfacing works exactly as it does for a port: flagged, the value is in the
// instance config and the value set here is the default a profile may override;
// unflagged, the profile cannot reach it and the value here is what the node uses.
// The badge reports which of those is in force, so a field reads with the same
// at-a-glance state a port card's badges give.
//
// A graph-only field carries no toggle at all: the type declares that no profile
// reaches it, so offering the choice would offer a state validation rejects. The
// badge stays, saying the value is fixed on the graph.
function ValueFieldRow({ field, config, applyEdit }: ValueFieldRowProps) {
  const value = Object.prototype.hasOwnProperty.call(config?.values ?? {}, field.name)
    ? config?.values[field.name]
    : field.defaultValue;
  const surfaced = config?.surfacedInputs.includes(field.name) === true;
  const graphOnly = field.typeDefinition?.isGraphOnly === true;

  return (
    <LabeledField
      label={humanizeName(field.name)}
      accessory={
        <div className="labeled-field__actions">
          {!graphOnly && (
            <SurfaceToggle
              checked={surfaced}
              onChange={(checked) => applyEdit({ kind: checked ? "surface" : "unsurface" })}
            />
          )}
          <Badge
            tone={surfaced ? "info" : "detail"}
            tooltip={
              graphOnly
                ? GRAPH_ONLY_FIELD_MEANING
                : surfaced
                  ? SURFACED_FIELD_MEANING
                  : FIXED_FIELD_MEANING
            }
          >
            {surfaced ? "configurable" : "fixed"}
          </Badge>
        </div>
      }
    >
      {field.typeDefinition ? (
        <FieldWidget
          typeDefinition={field.typeDefinition}
          typeName={field.typeName}
          value={value}
          onChange={(next) =>
            applyEdit(
              surfaced ? { kind: "default", value: next } : { kind: "fix", value: next },
            )
          }
        />
      ) : (
        <span className="node-inspector__note">Type is not registered</span>
      )}
    </LabeledField>
  );
}
