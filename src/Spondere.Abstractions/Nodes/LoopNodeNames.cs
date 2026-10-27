namespace Spondere.Abstractions.Nodes;

/// <summary>The type names and port names of the built-in loop nodes, in one table.</summary>
/// <remarks>
/// This smells but it is done deliberately.
/// The loop nodes are in the node assembly and the loop checks are in the engine assembly.
/// The only assembly both of them reference is the Abstractions, so the table lives here: the nodes declare their ports from
/// these constants, and the validator checks match against the same constants.
/// One home means a rename touches one file. and there cannot be drift between the nodes & validator naming.
/// Plugin authors never need to implement or reference the loop nodes.
/// The alternative - a copy of these strings in each assembly - it will compile today but will drift after the first rename.
/// A drifted name will not fail loudly: the checks will stop recognizing the loop, and the loop's valid wiring will be
/// reported as a defect. this can cause a misleading error that will be a pain to debug and I consider it worse than one product name
/// table on the plugins assembly.
/// </remarks>
public static class LoopNodeNames
{
    /// <summary>The registered type name of the loop entry node.</summary>
    public const string EntryType = "LoopEntry";

    /// <summary>The registered type name of the loop exit node.</summary>
    public const string ExitType = "LoopExit";

    /// <summary>The name of the loop entry's activation input port.</summary>
    public const string EntryInputPort = "input";

    /// <summary>The name of the loop entry's loop-body output port.</summary>
    public const string EntryLoopBodyPort = "loop body";

    /// <summary>The name of the loop entry's current-iteration output port.</summary>
    public const string EntryIterationPort = "iteration";

    /// <summary>The name of the loop exit's condition input port.</summary>
    public const string ExitConditionPort = "condition";

    /// <summary>The name of the loop exit's declared-maximum input port.</summary>
    public const string ExitMaxPort = "max iterations";

    /// <summary>The name of the loop exit's back-edge output port.</summary>
    public const string ExitLoopPort = "loop";

    /// <summary>The name of the loop exit's continuation output port.</summary>
    public const string ExitContinuePort = "continue";
}
