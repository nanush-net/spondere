import { useEffect, useState, type MouseEvent, type ReactNode } from "react";
import { ChevronDown, ChevronRight, Folder, Pencil, Trash2 } from "lucide-react";
import { useQueryClient } from "@tanstack/react-query";
import { groupStreamsByFolder, validateFolderName } from "../../lib/streamFolders";
import { folderGroupKey, useFolderCollapse } from "../../store/folderCollapseStore";
import { useHubs } from "../../connection/HubContext";
import { queryKeys } from "../../queries/keys";
import { EditableName } from "../ui/EditableName";
import { OverflowMenu } from "../ui/OverflowMenu";
import { DeleteFolderModal } from "./FolderModals";
import type { EventStream } from "../../types/entities";

interface GroupedStreamListProps {
  instanceId: string;
  // The instance's folder registry, in creation order.
  registry: string[];
  // The streams to render, already ordered by the caller (the roster sort).
  streams: EventStream[];
  // Renders one row; the caller owns row behavior (selection checkbox in the
  // roster, plain rows elsewhere).
  renderRow: (stream: EventStream) => ReactNode;
}

// The grouped stream list shared by the roster and the catalog/projects cards:
// unfiled streams render first with no header, then one collapsible group per
// folder. A group with no streams still renders its header, so a newly created
// folder has a visible result. Group order follows member order in the input;
// empty folders trail in registry order.
export function GroupedStreamList({ instanceId, registry, streams, renderRow }: GroupedStreamListProps) {
  const { unfiled, groups } = groupStreamsByFolder(streams, registry);
  const pruneStale = useFolderCollapse((state) => state.pruneStale);
  const groupKeys = groups.map((group) => folderGroupKey(instanceId, group.folder));
  const groupKeySignature = groupKeys.join("\u0001");

  // Drop collapse keys for folders that no longer exist (renamed or deleted).
  useEffect(() => {
    pruneStale(instanceId, groupKeySignature ? groupKeySignature.split("\u0001") : []);
  }, [instanceId, groupKeySignature, pruneStale]);

  return (
    <>
      {unfiled.map((stream) => (
        <div key={stream.id}>{renderRow(stream)}</div>
      ))}
      {groups.map((group) => (
        <FolderGroup
          key={group.folder}
          instanceId={instanceId}
          folder={group.folder}
          registry={registry}
          streams={streams}
          isEmpty={group.streams.length === 0}
        >
          {group.streams.map((stream) => (
            <div key={stream.id}>{renderRow(stream)}</div>
          ))}
        </FolderGroup>
      ))}
    </>
  );
}

// One folder's header row plus its indented children. The header carries the
// collapse toggle, the folder rename (via the ... menu and EditableName), and
// collapse state persisted per instance and folder.
function FolderGroup({
  instanceId,
  folder,
  registry,
  streams,
  isEmpty,
  children,
}: {
  instanceId: string;
  folder: string;
  registry: string[];
  streams: EventStream[];
  isEmpty: boolean;
  children: ReactNode;
}) {
  const { entity } = useHubs();
  const queryClient = useQueryClient();
  const collapsedMap = useFolderCollapse((state) => state.collapsed);
  const setCollapsed = useFolderCollapse((state) => state.setCollapsed);
  const [renameToken, setRenameToken] = useState(0);
  const [renameError, setRenameError] = useState<string | null>(null);
  const [deleteOpen, setDeleteOpen] = useState(false);

  const key = folderGroupKey(instanceId, folder);
  const collapsed = collapsedMap[key] ?? isEmpty;
  const toggle = () => setCollapsed(key, !collapsed);

  // The whole row toggles the collapse. Clicks on buttons (caret, overflow
  // menu) and the rename input are excluded - the input because a click there
  // places the caret. The second click of a double-click is ignored so
  // double-clicking the name to rename it toggles only once, on the first.
  const onHeaderClick = (event: MouseEvent<HTMLDivElement>) => {
    if (event.detail > 1) return;
    const target = event.target as HTMLElement;
    if (target.closest("button, input")) return;
    toggle();
  };

  const commitRename = (next: string) => {
    const trimmed = next.trim();
    const problem = validateFolderName(trimmed, registry, folder);
    if (problem) {
      setRenameError(problem);
      return;
    }
    setRenameError(null);
    void (async () => {
      try {
        await entity.invoke("RenameStreamFolder", instanceId, folder, trimmed);
        // The registry lives on the instance and drives the roster's grouping;
        // refresh the roster, the instance, and the instances list (the
        // catalog and projects panes read it).
        await queryClient.invalidateQueries({ queryKey: queryKeys.roster() });
        await queryClient.invalidateQueries({ queryKey: queryKeys.instance(instanceId) });
        await queryClient.invalidateQueries({ queryKey: queryKeys.instances() });
      } catch {
        setRenameError("Could not rename the folder.");
      }
    })();
  };

  return (
    <div className="folder-group">
      <div className="folder-group-header" onClick={onHeaderClick}>
        <button
          type="button"
          className="folder-group-toggle"
          aria-expanded={!collapsed}
          aria-label={collapsed ? `Expand ${folder}` : `Collapse ${folder}`}
          onClick={toggle}
        >
          <span className="folder-group-caret" aria-hidden="true">
            {collapsed ? <ChevronRight size={10} /> : <ChevronDown size={10} />}
          </span>
          <Folder size={13} aria-hidden="true" className="folder-group-icon" />
        </button>
        <EditableName
          value={folder}
          onCommit={commitRename}
          className="folder-group-name"
          editRequestToken={renameToken}
        />
        <span className="folder-group-actions">
          <OverflowMenu
            label="Action"
            items={[
              { label: "Rename…", icon: Pencil, onSelect: () => setRenameToken((token) => token + 1) },
              { label: "Delete…", icon: Trash2, danger: true, onSelect: () => setDeleteOpen(true) },
            ]}
          />
        </span>
        {renameError && <span className="folder-group-error">{renameError}</span>}
      </div>
      {!collapsed && <div className="folder-group-rows">{children}</div>}
      <DeleteFolderModal
        open={deleteOpen}
        onClose={() => setDeleteOpen(false)}
        instanceId={instanceId}
        folder={folder}
        streams={streams}
      />
    </div>
  );
}
