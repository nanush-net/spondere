import { useState } from "react";
import { Badge } from "../ui/Badge";
import { Button } from "../ui/Button";
import type { NodeDescriptorDto } from "../../types/editor";
import type { VariableOptions } from "../config/VariableNameInput";
import type { EditorDocument } from "../../store/editorStore";
import { useEditorStore } from "../../store/editorStore";
import { CollapsibleSection } from "../ui/CollapsibleSection";

// The variable node's value type name, and the port a variable node carries its
// value on: a writer declares it as an input, a reader as an output. Together they
// identify a variable node by structure rather than by node type name.
const VARIABLE_NAME_TYPE = "VariableName";
const VALUE_PORT = "value";

// What one variable node's reference field offers, or null when the node is not a
// variable node.
//
// The type a variable holds is not on the reference: it is on the node's `value`
// port, so the candidates are the graph's declarations of that same type. A writer
// declares `value` as an input, which is what makes it the side that creates.
export function variableOptionsFor(
  editorKey: string,
  doc: EditorDocument | undefined,
  descriptor: NodeDescriptorDto | null,
): VariableOptions | null {
  if (!doc || !descriptor) return null;

  const referenceField = descriptor.valueFields.find((f) => f.typeName === VARIABLE_NAME_TYPE);
  if (!referenceField) return null;

  const writePort = descriptor.inputPorts.find((port) => port.name === VALUE_PORT);
  const readPort = descriptor.outputPorts.find((port) => port.name === VALUE_PORT);
  const ownPort = writePort ?? readPort;
  if (!ownPort) return null;

  const typeName = ownPort.typeName;

  return {
    declarations: doc.variables.filter((v) => v.typeName === typeName),
    isWriter: writePort != null,
    // No default is collected here, so the created variable carries an empty
    // one and fails the variable-default-required check until the author sets
    // it on the variable's row in this panel.
    createVariable: (name: string) => useEditorStore.getState().addVariable(editorKey, name, typeName, ""),
  };
}

// The graph's declared variables, shown when no node is selected.
//
// A variable belongs to the graph rather than to a node, so this is where it is
// seen, renamed, and deleted: one name, one owner. Renaming is one write, because
// every node references the variable by id. Deleting leaves the references in
// place - validation reports them - rather than silently unpicking nodes the author
// did not point at.
//
// The section is the same collapsible group the instance config page uses, so the
// two surfaces read as one system rather than two lists that happen to sit in the
// same pane.
export function VariablePanel({
  editorKey,
  doc,
  descriptors,
}: {
  editorKey: string;
  doc: EditorDocument;
  descriptors: NodeDescriptorDto[];
}) {
  const [draftName, setDraftName] = useState("");
  const [draftType, setDraftType] = useState("");
  const [draftDefault, setDraftDefault] = useState("");
  const [editingId, setEditingId] = useState<string | null>(null);
  const [editingName, setEditingName] = useState("");

  // The types a variable can hold are the types the graph's variable nodes carry,
  // read from the node registry rather than declared here.
  const variableTypes = variableTypesOf(descriptors);
  const typeInForce = draftType.length > 0 ? draftType : (variableTypes[0] ?? "");

  const add = () => {
    const name = draftName.trim();
    const defaultValue = draftDefault.trim() || emptyDefaultFor(typeInForce);
    if (name.length === 0 || typeInForce.length === 0 || defaultValue.length === 0) return;

    useEditorStore.getState().addVariable(editorKey, name, typeInForce, defaultValue);
    setDraftName("");
    setDraftDefault(emptyDefaultFor(typeInForce));
  };

  // Switching the variable's type re-defaults the default so the draft is always
  // a value of the selected type; a stale default from another type would be
  // rejected at validation time anyway.
  const pickType = (typeName: string) => {
    setDraftType(typeName);
    setDraftDefault(emptyDefaultFor(typeName));
  };

  const setRowDefault = (variableId: string, defaultValue: string) => {
    useEditorStore.getState().setVariableDefault(editorKey, variableId, defaultValue);
  };

  const commitRename = (variableId: string) => {
    const name = editingName.trim();
    if (name.length > 0) {
      useEditorStore.getState().renameVariable(editorKey, variableId, name);
    }
    setEditingId(null);
    setEditingName("");
  };

  return (
    <CollapsibleSection title="Variables">
      {variableTypes.length > 0 && (
        <CollapsibleSection title="Create Variable">
          <div className="variable-add">
            <input
              className="text-input text-input--single"
              placeholder="New variable name"
              aria-label="New variable name"
              value={draftName}
              onChange={(event) => setDraftName(event.target.value)}
              onKeyDown={(event) => {
                if (event.key === "Enter") add();
              }}
            />
            <select
              className="node-inspector__select node-inspector__select--compact"
              value={typeInForce}
              onChange={(event) => pickType(event.target.value)}
              aria-label="Variable type"
            >
              {variableTypes.map((typeName) => (
                <option key={typeName} value={typeName}>
                  {typeName}
                </option>
              ))}
            </select>
            <label className="variable-row__default">
              <span className="variable-row__default-label">default:</span>
              {defaultValueControl(typeInForce, draftDefault, setDraftDefault, "Default value")}
            </label>
            <Button size="s" variant="ghost" onClick={add}>
              Add
            </Button>
          </div>
        </CollapsibleSection>
      )}

      {doc.variables.length === 0 ? (
        <div className="node-inspector__note">
          The graph declares no variables. A write variable node creates one as you name it.
        </div>
      ) : (
        <ul className="variable-panel">
          {doc.variables.map((declaration) => (
            <li key={declaration.variableId} className="variable-row">
              {editingId === declaration.variableId ? (
                <input
                  className="text-input text-input--single variable-row__edit"
                  autoFocus
                  value={editingName}
                  onChange={(event) => setEditingName(event.target.value)}
                  onBlur={() => commitRename(declaration.variableId)}
                  onKeyDown={(event) => {
                    if (event.key === "Enter") commitRename(declaration.variableId);
                    if (event.key === "Escape") setEditingId(null);
                  }}
                />
              ) : (
                <span className="variable-row__name">{declaration.name}</span>
              )}

              <label className="variable-row__default">
                <span className="variable-row__default-label">default:</span>
                {defaultValueControl(
                  declaration.typeName,
                  declaration.defaultValue,
                  (value) => setRowDefault(declaration.variableId, value),
                  `Default value of ${declaration.name}`,
                )}
              </label>

              <div className="variable-row__actions">
                <Badge tone="detail" tooltip="The graph type this variable holds.">
                  {declaration.typeName}
                </Badge>

                <Button
                  size="s"
                  variant="ghost"
                  onClick={() => {
                    setEditingId(declaration.variableId);
                    setEditingName(declaration.name);
                  }}
                >
                  Rename
                </Button>

                <Button
                  size="s"
                  variant="ghost"
                  tone="danger"
                  onClick={() =>
                    useEditorStore.getState().removeVariable(editorKey, declaration.variableId)
                  }
                >
                  Delete
                </Button>
              </div>
            </li>
          ))}
        </ul>
      )}
    </CollapsibleSection>
  );
}

// The natural default for a freshly drafted variable of each type: a BoolFlag is
// false, an IntValue is 0, anything else starts empty for the author to fill in.
function emptyDefaultFor(typeName: string): string {
  switch (typeName) {
    case "BoolFlag":
      return "false";
    case "IntValue":
      return "0";
    default:
      return "";
  }
}

// The default-value control matching the variable's type: a checkbox for a
// BoolFlag, a number field for an IntValue, a text field for anything else.
// The stored value is the type's own serialized text, which is what the seed
// writes onto the stream and what the typed readers decode.
function defaultValueControl(
  typeName: string,
  value: string,
  onChange: (value: string) => void,
  ariaLabel: string,
) {
  if (typeName === "BoolFlag") {
    return (
      <input
        type="checkbox"
        className="variable-row__check"
        aria-label={ariaLabel}
        checked={value === "true"}
        onChange={(event) => onChange(event.target.checked ? "true" : "false")}
      />
    );
  }
  if (typeName === "IntValue") {
    return (
      <input
        type="number"
        className="text-input text-input--single variable-row__default-input"
        aria-label={ariaLabel}
        value={value}
        onChange={(event) => onChange(event.target.value)}
      />
    );
  }
  return (
    <input
      type="text"
      className="text-input text-input--single variable-row__default-input"
      aria-label={ariaLabel}
      value={value}
      onChange={(event) => onChange(event.target.value)}
    />
  );
}

// The graph types a variable node can hold, read from the registered descriptors.
// A type that appears on no variable node in this graph is still offered, because
// the declaration may be made before its nodes are placed.
function variableTypesOf(descriptors: NodeDescriptorDto[]): string[] {
  const types = new Set<string>();

  for (const descriptor of descriptors) {
    const isVariableNode = descriptor.valueFields.some((f) => f.typeName === VARIABLE_NAME_TYPE);
    if (!isVariableNode) continue;

    const writePort = descriptor.inputPorts.find((port) => port.name === VALUE_PORT);
    const readPort = descriptor.outputPorts.find((port) => port.name === VALUE_PORT);
    const ownPort = writePort ?? readPort;
    if (ownPort) types.add(ownPort.typeName);
  }

  return [...types].sort();
}
