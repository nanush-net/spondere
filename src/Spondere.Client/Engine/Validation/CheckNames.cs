namespace Spondere.Client.Engine.Validation;

/// <summary>The check names the validator reports and the editor runs one at a time.</summary>
/// <remarks>
/// Every mint site and every dispatch arm names a check through this class, so a check cannot be reported under a
/// name the dispatcher does not know.
/// The web client mirrors the names it fires in its CheckName type (src/Spondere.Client.Web/src/queries/useRunCheck.ts);
/// the values are a wire contract and must not change without updating that type.
/// The doc on each constant states what the check holds, so a reader reads the constant as the check
/// it represents.
/// </remarks>
internal static class CheckNames
{
    /// <summary>Checks that every node's type is registered.</summary>
    public const string NodeTypeRegistered = "node-type-registered";

    /// <summary>Checks that every edge's endpoint nodes exist in the graph.</summary>
    public const string EdgeNodeExists = "edge-node-exists";

    /// <summary>Checks that every edge's endpoint nodes declare the wired ports.</summary>
    public const string EdgePortExists = "edge-port-exists";

    /// <summary>Checks that the two ports an edge connects carry matching types.</summary>
    public const string EdgeTypeMatch = "edge-type-match";

    /// <summary>Checks that a node's config choices fit the value kinds its types carry.</summary>
    public const string ConfigValueKind = "config-value-kind";

    /// <summary>Checks that a binding's control id names a control on exactly one declared projection.</summary>
    public const string ControlBindingControlIdUnique = "control-binding-control-id-unique";

    /// <summary>Checks that a binding's trigger node exists in the graph and accepts a trigger invocation.</summary>
    public const string ControlBindingNodeExists = "control-binding-node-exists";

    /// <summary>Checks that the bound node can carry the payload type the control produces.</summary>
    public const string ControlBindingPayloadType = "control-binding-payload-type";

    /// <summary>Checks that no two controls of one projection bind the same node.</summary>
    public const string ControlBindingNodeUnique = "control-binding-node-unique";

    /// <summary>Checks that the entry node exists in the graph and accepts a trigger invocation.</summary>
    public const string EntryNodeExists = "entry-node-exists";

    /// <summary>Checks that the entry node outputs a string payload.</summary>
    public const string EntryNodePayloadType = "entry-node-payload-type";

    /// <summary>Checks that the graph carries no cycle outside a loop back-edge.</summary>
    public const string LoopCycle = "loop-cycle";

    /// <summary>Checks that every loop entry's input port has a source outside its own back-edge.</summary>
    public const string LoopEntrySource = "loop-entry-source";

    /// <summary>Checks that every loop exit's condition port has a source.</summary>
    public const string LoopExitCondition = "loop-exit-condition";

    /// <summary>Checks that every loop block is closed by exactly one exit, and each back-edge pairs a reachable entry and exit.</summary>
    public const string LoopExitPairing = "loop-exit-pairing";

    /// <summary>Checks that every input port of every node inside a loop block is fed only by sources that re-fire.</summary>
    public const string LoopInputStarvation = "loop-input-starvation";

    /// <summary>Checks that every variable declares a default value.</summary>
    public const string VariableDefaultRequired = "variable-default-required";

    /// <summary>Checks that every variable id is declared once.</summary>
    public const string VariableIdUnique = "variable-id-unique";

    /// <summary>Checks that no two variables of one type carry one name.</summary>
    public const string VariableNameUnique = "variable-name-unique";

    /// <summary>Checks that every variable node references a declared variable.</summary>
    public const string VariableReference = "variable-reference";

    /// <summary>Checks that every variable with readers has a writer.</summary>
    public const string VariableWriter = "variable-writer";
}
