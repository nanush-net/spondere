namespace Spondere.Core.Policy;

/// <summary>One dispatch grant: an instance the calling instance may dispatch to.</summary>
/// <remarks>
/// A grant permits dispatch to the named instance on every stream of it, including new ones.
/// The instance settings surface stores one rule per granted instance; the whole set is replaced on every write.
/// </remarks>
public sealed record DispatchRule(string InstanceId);
