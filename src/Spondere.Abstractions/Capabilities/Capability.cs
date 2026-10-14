namespace Spondere.Abstractions.Capabilities;

// Helper for declaring capabilities on a NodeDescriptor. Replaces string-based
// CapabilityNames with type-safe generic declarations.
public static class Capability
{
    public static IReadOnlyList<Type> Use<T1>() where T1 : ICapability
        => [typeof(T1)];

    public static IReadOnlyList<Type> Use<T1, T2>()
        where T1 : ICapability
        where T2 : ICapability
        => [typeof(T1), typeof(T2)];

    public static IReadOnlyList<Type> Use<T1, T2, T3>()
        where T1 : ICapability
        where T2 : ICapability
        where T3 : ICapability
        => [typeof(T1), typeof(T2), typeof(T3)];

    public static IReadOnlyList<Type> Use<T1, T2, T3, T4>()
        where T1 : ICapability
        where T2 : ICapability
        where T3 : ICapability
        where T4 : ICapability
        => [typeof(T1), typeof(T2), typeof(T3), typeof(T4)];
}