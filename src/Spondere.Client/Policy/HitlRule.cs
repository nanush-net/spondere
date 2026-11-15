namespace Spondere.Client.Policy;

/// <summary>One HITL requirement: a tool at a scope needs a human resolution before it runs.</summary>
/// <remarks>
/// The rules carry project, instance, and stream scope and live in the
/// project entity data on the server. Requirements accumulate across scopes:
/// any scope's requirement applies, and a lower scope adds a requirement,
/// never removes one. The rule schema settles with the HITL policy schema.
/// </remarks>
internal sealed class HitlRule
{
    /// <summary>Creates a HITL requirement.</summary>
    /// <param name="scope">Scope the requirement applies at.</param>
    /// <param name="toolName">Tool the requirement names, or null when it names no tool.</param>
    internal HitlRule(HitlScope scope, string? toolName)
    {
        Scope = scope;
        ToolName = toolName;
    }

    /// <summary>Scope the requirement applies at.</summary>
    internal HitlScope Scope { get; }

    /// <summary>Tool the requirement names, or null when it names no tool.</summary>
    internal string? ToolName { get; }
}

/// <summary>The scope a HITL requirement applies at.</summary>
internal enum HitlScope
{
    /// <summary>The requirement applies to every call in the project.</summary>
    Project,

    /// <summary>The requirement applies to every call on the instance.</summary>
    Instance,

    /// <summary>The requirement applies to every call on the stream.</summary>
    Stream,
}
