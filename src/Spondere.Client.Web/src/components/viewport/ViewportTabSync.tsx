import { useEffect } from "react";
import { Actions, TabNode, type Model } from "flexlayout-react";
import { useRoster } from "../../queries/useRoster";
import { useEditorStore } from "../../store/editorStore";

// Keeps the outer FlexLayout tab titles in sync with the names their content
// carries. A tab's title is a snapshot taken when the tab opened, so every
// surface whose name can change afterwards needs a rename pushed to the model.
//
// Two sources, one reason:
//   streams   - the roster cache holds the live stream name.
//   archetypes - the editor document holds the live name. A rename is a local
//                edit (save is separate), so the store is the only place that
//                knows, and undo/redo route through it too.
//
// Renders nothing - it exists only for the side effect.
export function ViewportTabSync({ model }: { model: Model }) {
  const { data } = useRoster();
  const editors = useEditorStore((s) => s.editors);

  useEffect(() => {
    if (!data) return;

    for (const stream of data.streams) {
      const tabId = `stream-${stream.id}`;
      const node = model.getNodeById(tabId);

      if (node instanceof TabNode && node.getName() !== stream.name) {
        model.doAction(Actions.renameTab(tabId, stream.name));
      }
    }
  }, [data, model]);

  useEffect(() => {
    for (const [editorKey, doc] of Object.entries(editors)) {
      const tabId = `editor-${editorKey}`;
      const node = model.getNodeById(tabId);

      // An empty name is a rename in progress, not a title: hold the last good
      // one rather than blanking the tab mid-edit.
      if (doc.name.length === 0) continue;

      if (node instanceof TabNode && node.getName() !== doc.name) {
        model.doAction(Actions.renameTab(tabId, doc.name));
      }
    }
  }, [editors, model]);

  return null;
}
