namespace Spondere.Abstractions.Capabilities;

/// <summary>Declares the capabilities a node requires, by type.</summary>
/// <remarks>
/// Returns the capability types for the <c>Capabilities</c> field of a node descriptor. A node resolves
/// a declared capability through <see cref="Nodes.INodeContext.GetCapability{T}"/>; a capability the run
/// does not grant resolves to null.
/// </remarks>
public static class Capability
{
    /// <summary>Declares one required capability.</summary>
    /// <typeparam name="T1">The capability interface.</typeparam>
    /// <returns>The declared capability types. Never null.</returns>
    public static IReadOnlyList<Type> Use<T1>() where T1 : ICapability
        => [typeof(T1)];

    /// <summary>Declares two required capabilities.</summary>
    /// <typeparam name="T1">The first capability interface.</typeparam>
    /// <typeparam name="T2">The second capability interface.</typeparam>
    /// <returns>The declared capability types. Never null.</returns>
    public static IReadOnlyList<Type> Use<T1, T2>()
        where T1 : ICapability
        where T2 : ICapability
        => [typeof(T1), typeof(T2)];

    /// <summary>Declares three required capabilities.</summary>
    /// <typeparam name="T1">The first capability interface.</typeparam>
    /// <typeparam name="T2">The second capability interface.</typeparam>
    /// <typeparam name="T3">The third capability interface.</typeparam>
    /// <returns>The declared capability types. Never null.</returns>
    public static IReadOnlyList<Type> Use<T1, T2, T3>()
        where T1 : ICapability
        where T2 : ICapability
        where T3 : ICapability
        => [typeof(T1), typeof(T2), typeof(T3)];

    /// <summary>Declares four required capabilities.</summary>
    /// <typeparam name="T1">The first capability interface.</typeparam>
    /// <typeparam name="T2">The second capability interface.</typeparam>
    /// <typeparam name="T3">The third capability interface.</typeparam>
    /// <typeparam name="T4">The fourth capability interface.</typeparam>
    /// <returns>The declared capability types. Never null.</returns>
    public static IReadOnlyList<Type> Use<T1, T2, T3, T4>()
        where T1 : ICapability
        where T2 : ICapability
        where T3 : ICapability
        where T4 : ICapability
        => [typeof(T1), typeof(T2), typeof(T3), typeof(T4)];
}
