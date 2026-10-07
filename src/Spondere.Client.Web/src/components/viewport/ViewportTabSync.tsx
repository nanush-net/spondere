import { useEffect } from "react";
import { Actions, TabNode, type Model } from "flexlayout-react";
import { useRoster } from "../../queries/useRoster";

// Keeps the outer FlexLayout tab titles in sync with the roster's stream names
// (D-UI-052). A tab's title is a snapshot taken when the tab opened; when a
// stream is renamed the roster cache changes and this renames the matching tab.
// Renders nothing - it exists only for the side effect.
export function ViewportTabSync({ model }: { model: Model }) {
  const { data } = useRoster();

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

  return null;
}
