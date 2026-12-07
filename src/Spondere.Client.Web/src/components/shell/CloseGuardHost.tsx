import { useCallback, useEffect, useState } from "react";
import { Actions, type Model } from "flexlayout-react";
import { useQueryClient } from "@tanstack/react-query";
import { useSaveArchetype } from "../../queries/useSaveArchetype";
import { useUpdateProfile } from "../../queries/useUpdateProfile";
import { useApplyConfigOverride } from "../../queries/useStreamConfig";
import { useHubs } from "../../connection/HubContext";
import { queryKeys } from "../../queries/keys";
import {
  isTargetDirty,
  performTabClose,
  resolveTabCloseTarget,
  saveTarget,
  type TabCloseTarget,
  type TabSaveActions,
} from "../../lib/closeGuard";
import { UnsavedCloseModal } from "../canvas/UnsavedCloseModal";
import type { StreamConfigDto } from "../../types/config";
import type { ToolPolicyDto } from "../../types/entities";

interface CloseGuardHostProps {
  getModel: () => Model;
  // Filled with the close-request function so the shell's Layout (onAction) and
  // middle-click handler route every tab close through the one guard.
  closeRequestRef: { current: ((tabId: string) => void) | null };
}

interface PendingClose {
  tabId: string;
  target: TabCloseTarget;
}

// Hosts the unsaved-close guard inside the query and hub providers. It exposes
// one close-request function (via closeRequestRef) that both close paths call:
// a clean tab closes immediately, a dirty tab opens the Save/Discard/Cancel
// prompt. The save actions are built from the surface mutations here, so the
// guard module stays free of hooks.
export function CloseGuardHost({ getModel, closeRequestRef }: CloseGuardHostProps) {
  const queryClient = useQueryClient();
  const saveArchetype = useSaveArchetype();
  const updateProfile = useUpdateProfile();
  const applyOverride = useApplyConfigOverride();
  const { policy } = useHubs();
  const [pending, setPending] = useState<PendingClose | null>(null);
  const [saving, setSaving] = useState(false);

  const requestClose = useCallback(
    (tabId: string) => {
      const model = getModel();
      const target = resolveTabCloseTarget(model, tabId);

      if (target && isTargetDirty(target)) {
        setPending({ tabId, target });
        return;
      }
      if (target) performTabClose(model, tabId, target);
      else model.doAction(Actions.deleteTab(tabId));
    },
    [getModel],
  );

  useEffect(() => {
    closeRequestRef.current = requestClose;
    return () => {
      closeRequestRef.current = null;
    };
  }, [closeRequestRef, requestClose]);

  const actions: TabSaveActions = {
    saveArchetype: (editorKey) => saveArchetype.mutateAsync(editorKey),
    updateProfile: (params) => updateProfile.mutateAsync(params),
    applyOverride: (params) => applyOverride.mutateAsync(params),
    readStreamConfig: (streamId) =>
      queryClient.getQueryData<StreamConfigDto | null>(queryKeys.streamConfig(streamId)),
    readStreamToolPolicy: (streamId) =>
      queryClient.getQueryData<ToolPolicyDto[]>(queryKeys.streamToolPolicy(streamId)),
    writeInstanceToolRules: (instanceId, rules) =>
      policy.invoke("WriteInstanceToolRules", instanceId, rules),
    writeInstanceDispatchRules: (instanceId, rules) =>
      policy.invoke("WriteInstanceDispatchPolicy", instanceId, rules),
    writeStreamToolPolicyOverride: (streamId, toolName, restriction) =>
      policy.invoke("WriteStreamToolPolicyOverride", streamId, toolName, restriction),
    invalidateToolPolicy: (scope, id) => {
      void queryClient.invalidateQueries({
        queryKey: scope === "instance" ? queryKeys.instanceToolPolicy(id) : queryKeys.streamToolPolicy(id),
      });
    },
    invalidateInstanceDispatchPolicy: (instanceId) => {
      void queryClient.invalidateQueries({
        queryKey: queryKeys.instanceDispatchPolicy(instanceId),
      });
    },
  };

  const handleSave = async () => {
    if (!pending) return;
    setSaving(true);
    try {
      await saveTarget(pending.target, actions);
      performTabClose(getModel(), pending.tabId, pending.target);
      setPending(null);
    } catch {
      // Keep the prompt open on a failed save so the user can retry or discard.
    } finally {
      setSaving(false);
    }
  };

  const handleDiscard = () => {
    if (!pending) return;
    performTabClose(getModel(), pending.tabId, pending.target);
    setPending(null);
  };

  const handleCancel = () => setPending(null);

  return (
    <UnsavedCloseModal
      target={pending?.target ?? null}
      saving={saving}
      onSave={() => void handleSave()}
      onDiscard={handleDiscard}
      onCancel={handleCancel}
    />
  );
}
