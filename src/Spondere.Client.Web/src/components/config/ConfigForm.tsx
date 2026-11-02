import { Fragment } from "react";
import { ConfigField } from "./ConfigField";
import { CollapsibleSection } from "../ui/CollapsibleSection";
import { humanizeName } from "../../lib/humanize";
import { groupBy } from "../../lib/groupBy";
import { isSetValue } from "../../lib/configUtils";
import type {
  ConfigInputDto,
  ConfigIssueDto,
  ConfigPageLayout,
  ConfigSurface,
} from "../../types/wire";

interface ConfigFormProps {
  surface: ConfigSurface;
  layout: ConfigPageLayout;
  values: Record<string, unknown>;
  // The source each value resolves through, keyed by config key. Absent for a
  // key the level does not set.
  sources: Record<string, string>;
  issues: ConfigIssueDto[];
  // Stream config only: fields the stream overrides (revert affordance).
  // Absent for instance config, which has no overrides.
  overriddenKeys?: Set<string>;
  onRevert?: (key: string) => void;
  // Instance config only: drop the level's own value so the field inherits.
  // Absent for stream config, whose revert already returns to the base value.
  onUnset?: (key: string) => void;
  onChange: (key: string, value: unknown, source: string) => void;
}

interface RenderItem {
  input: ConfigInputDto;
  label: string | null;
}

// A group of items within a section. A section authored by the user renders one
// flat subsection (label null - no heading); the Default container renders one
// subsection per node, headed by the node's name, so unplaced inputs stay
// attributable to their node.
interface RenderSubsection {
  id: string;
  label: string | null;
  items: RenderItem[];
}

interface RenderSection {
  id: string;
  label: string;
  collapsible: boolean;
  subsections: RenderSubsection[];
}

const EMPTY_KEYS = new Set<string>();
const noop = () => {};

// Shared form renderer. There is one path: the authored layout's sections
// render in order, and surfaced inputs it does not reference land in a
// "Default" container (grouped per node). A new archetype ships an empty
// authored layout, so all its inputs start in Default until the author places
// them. Issues are mapped to their fields by config key.
export function ConfigForm({
  surface,
  layout,
  values,
  sources,
  issues,
  overriddenKeys = EMPTY_KEYS,
  onRevert = noop,
  onUnset,
  onChange,
}: ConfigFormProps) {
  // A fixed input is pinned on the graph, so no profile can set it: it is not
  // user-configurable and never renders here.
  const inputs = surface.inputs.filter((input) => !input.fixedValue);
  const inputByKey = new Map(inputs.map((input) => [input.key, input]));
  const issuesByKey = buildIssuesByKey(issues);
  const sections = buildSections({ ...surface, inputs }, layout, inputByKey);

  // Whether a field carries its own value at this level rather than inheriting
  // one from below. This is the union of the two marks a field can carry, so a
  // group's heading color cannot disagree with the stripes inside it: a group is
  // marked exactly when at least one of its fields is.
  //
  // A bound field never draws a stripe - a control owns it, so it takes no value
  // here - and must not mark its group either, or a heading would light up with
  // nothing marked beneath it.
  const holdsOwnValue = (key: string) => {
    const input = inputByKey.get(key);
    if (!input || input.controlBinding !== null) return false;
    return overriddenKeys.has(key) || (onUnset !== undefined && isSetValue(values[key]));
  };

  const anyMarked = (items: RenderItem[]) =>
    items.some(({ input }) => holdsOwnValue(input.key));

  const renderItems = (items: RenderItem[]) =>
    items.map(({ input, label }) => (
      <ConfigField
        key={input.key}
        input={input}
        label={label}
        value={values[input.key]}
        source={sources[input.key] ?? null}
        issues={issuesByKey.get(input.key) ?? []}
        overridden={overriddenKeys.has(input.key)}
        marked={holdsOwnValue(input.key)}
        onRevert={() => onRevert(input.key)}
        onUnset={onUnset ? () => onUnset(input.key) : undefined}
        onChange={onChange}
      />
    ));

  return (
    <div className="config-form">
      {sections.map((section) => (
        <CollapsibleSection
          key={section.id}
          title={section.label}
          collapsible={section.collapsible}
          // A field's accent stripe paints in the gutter beside it, so the body
          // leaves that much room on its left.
          bodyInset
        >
          {section.subsections.map((subsection) =>
            // A labelled subsection is a per-node group (Default container): its
            // own collapsible section, one step in. An unlabelled one is the
            // authored section's own flat content - no nested heading.
            subsection.label === null ? (
              <Fragment key={subsection.id}>{renderItems(subsection.items)}</Fragment>
            ) : (
              <CollapsibleSection
                key={subsection.id}
                title={subsection.label}
                nested
                marked={anyMarked(subsection.items)}
                bodyInset
              >
                {renderItems(subsection.items)}
              </CollapsibleSection>
            ),
          )}
        </CollapsibleSection>
      ))}
    </div>
  );
}

function buildIssuesByKey(issues: ConfigIssueDto[]): Map<string, ConfigIssueDto[]> {
  return groupBy(issues, (issue) => issue.key);
}

function buildSections(
  surface: ConfigSurface,
  layout: ConfigPageLayout,
  inputByKey: Map<string, ConfigInputDto>,
): RenderSection[] {
  const referenced = new Set<string>();
  const sections: RenderSection[] = [];

  for (const section of layout.sections) {
    const items: RenderItem[] = [];
    for (const item of section.items) {
      const input = inputByKey.get(item.key);
      if (!input) continue;
      referenced.add(item.key);
      items.push({ input, label: item.labelOverride });
    }

    if (items.length === 0) continue;

    // An authored section is one flat group - the user's own grouping, no
    // per-node heading.
    sections.push({
      id: section.id,
      label: section.labelOverride ?? humanizeName(items[0].input.nodeDisplayName),
      collapsible: section.collapsible,
      subsections: [{ id: section.id, label: null, items }],
    });
  }

  // Default container: surfaced inputs the layout does not reference, grouped
  // into one named subsection per node so each unplaced input stays
  // attributable to its node.
  const unreferenced = surface.inputs.filter((input) => !referenced.has(input.key));
  if (unreferenced.length > 0) {
    sections.unshift({
      id: "default",
      label: "Default",
      collapsible: true,
      subsections: subsectionsByNode(unreferenced),
    });
  }

  return sections;
}

// Group inputs into one subsection per node, headed by the node's display name.
function subsectionsByNode(inputs: ConfigInputDto[]): RenderSubsection[] {
  const byNode = groupBy(inputs, (input) => input.nodeId);

  return Array.from(byNode.entries()).map(([nodeId, nodeInputs]) => ({
    id: nodeId,
    label: humanizeName(nodeInputs[0].nodeDisplayName),
    items: nodeInputs.map((input) => ({ input, label: null })),
  }));
}
