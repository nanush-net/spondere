namespace Spondere.Client.Gate;

/// <summary>Whether a declared parameter names exactly the path it touches or a root whose runtime footprint the tool discovers.</summary>
internal enum GatePathScope
{
    /// <summary>The parameter names exactly the path it touches.</summary>
    SinglePath,

    /// <summary>The parameter is a root; the tool discovers further paths at runtime and its declared footprint must cover them.</summary>
    Scope,
}
