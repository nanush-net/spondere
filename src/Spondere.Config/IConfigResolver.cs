using Spondere.Abstractions.Types;
using Spondere.Core.Config;

namespace Spondere.Config;

// Config resolver seam (client.md composition seams). Resolves
// config-surfaced inputs to runtime values via two chains:
// - Free-form: profile value -> graph default (D-CS-018)
// - Pool: profile reference -> ITypeValidator.ValidateAsync (D-CS-019, D-CS-041)
// Node default is node-internal fallback, not in the resolver chain (D-GE-058).
public interface IConfigResolver
{
    Task<ResolutionResult> ResolveAsync(
        ConfigSurface surface,
        Profile profile,
        PoolContext? poolContext,
        CancellationToken cancellationToken);
}