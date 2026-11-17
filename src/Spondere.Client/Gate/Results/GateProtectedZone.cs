namespace Spondere.Client.Gate;

/// <summary>One region of a compiled envelope that no touch reaches, with the layer that denied it.</summary>
/// <remarks>
/// The provenance decides how the denial is reported: a layer the admin delivered hides the path, and a layer the
/// user authored reports the denial.
/// </remarks>
internal sealed class GateProtectedZone
{
    /// <summary>Creates an excluded region.</summary>
    /// <param name="path">The region's path, in canonical form.</param>
    /// <param name="protectedType">The layer that denied the region.</param>
    internal GateProtectedZone(string path, GateProtectedZoneType protectedType)
    {
        Path = path;
        ProtectedType = protectedType;
    }

    /// <summary>The region's path, in canonical form.</summary>
    internal string Path { get; }

    /// <summary>The layer that denied the region.</summary>
    internal GateProtectedZoneType ProtectedType { get; }
}

/// <summary>The layer that denied an excluded region.</summary>
internal enum GateProtectedZoneType
{
    /// <summary>The secrets zone.</summary>
    SecretsZone,

    /// <summary>The safety config zone.</summary>
    SafetyConfigZone,

    /// <summary>The client policy folder.</summary>
    PolicyFolder,
}
