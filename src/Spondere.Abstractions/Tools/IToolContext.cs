using System.Diagnostics.CodeAnalysis;

namespace Spondere.Abstractions.Tools;

public interface IToolContext
{
    IReadOnlyDictionary<string, object> ParameterValues { get; }

    T? GetCapability<T>() where T : class;
    bool TryGetCapability<T>(out T? capability) where T : class;
}
