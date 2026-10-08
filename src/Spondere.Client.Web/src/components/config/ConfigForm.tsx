import { ConfigField } from "./ConfigField";
import { ConfigSection } from "./ConfigSection";
import { humanizeName } from "./fieldLabels";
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
  issues: ConfigIssueDto[];
  overriddenKeys: Set<string>;
  onRevert: (key: string) => void;
  onChange: (key: string, value: unknown, source: string) => void;
}

interface RenderItem {
  input: ConfigInputDto;
  label: string | null;
}

interface RenderSection {
  id: string;
  label: string;
  collapsible: boolean;
  items: RenderItem[];
}

// Shared form renderer. Sections come from the authored layout when present;
// otherwise a default layout is generated (one section per node). Surfaced
// inputs the layout does not reference land in a "Default" container. Issues
// are mapped to their fields by config key.
export function ConfigForm({
  surface,
  layout,
  values,
  issues,
  overriddenKeys,
  onRevert,
  onChange,
}: ConfigFormProps) {
  const inputByKey = new Map(surface.inputs.map((input) => [input.key, input]));
  const issuesByKey = buildIssuesByKey(issues);
  const sections = buildSections(surface, layout, inputByKey);

  return (
    <div className="config-form">
      {sections.map((section) => (
        <ConfigSection
          key={section.id}
          label={section.label}
          collapsible={section.collapsible}
        >
          {section.items.map(({ input, label }) => (
            <ConfigField
              key={input.key}
              input={input}
              label={label}
              value={values[input.key]}
              issues={issuesByKey.get(input.key) ?? []}
              overridden={overriddenKeys.has(input.key)}
              onRevert={() => onRevert(input.key)}
              onChange={onChange}
            />
          ))}
        </ConfigSection>
      ))}
    </div>
  );
}

function buildIssuesByKey(issues: ConfigIssueDto[]): Map<string, ConfigIssueDto[]> {
  const byKey = new Map<string, ConfigIssueDto[]>();
  for (const issue of issues) {
    const list = byKey.get(issue.key) ?? [];
    list.push(issue);
    byKey.set(issue.key, list);
  }
  return byKey;
}

function buildSections(
  surface: ConfigSurface,
  layout: ConfigPageLayout,
  inputByKey: Map<string, ConfigInputDto>,
): RenderSection[] {
  if (layout.sections.length === 0) return generateDefaultSections(surface);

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

    sections.push({
      id: section.id,
      label: section.labelOverride ?? humanizeName(items[0].input.nodeDisplayName),
      collapsible: section.collapsible,
      items,
    });
  }

  // Default container: surfaced inputs the layout does not reference.
  const unreferenced = surface.inputs.filter((input) => !referenced.has(input.key));
  if (unreferenced.length > 0) {
    sections.unshift({
      id: "default",
      label: "Default",
      collapsible: true,
      items: unreferenced.map((input) => ({ input, label: null })),
    });
  }

  return sections;
}

// No authored layout: one section per node, in surface order, labelled by the
// node display name.
function generateDefaultSections(surface: ConfigSurface): RenderSection[] {
  const byNode = new Map<string, ConfigInputDto[]>();
  for (const input of surface.inputs) {
    const list = byNode.get(input.nodeId) ?? [];
    list.push(input);
    byNode.set(input.nodeId, list);
  }

  return Array.from(byNode.entries()).map(([nodeId, inputs]) => ({
    id: nodeId,
    label: humanizeName(inputs[0].nodeDisplayName),
    collapsible: true,
    items: inputs.map((input) => ({ input, label: null })),
  }));
}
