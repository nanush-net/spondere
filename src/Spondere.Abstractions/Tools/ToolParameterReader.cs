namespace Spondere.Abstractions.Tools;

public sealed class ToolParameterReader
{
    private readonly IReadOnlyDictionary<string, object> _values;
    private List<string> _failures;
    public bool HasFailures => _failures.Count > 0;
    public string FailureReasons => string.Join("; ", _failures);

    public ToolParameterReader(IReadOnlyDictionary<string, object> values)
    {
        _values = values;
        _failures = new List<string>();
    }

    public ToolParameterReader GetRequired<T>(string paramName, out T value)
    {
        if (_values.TryGetValue(paramName, out object? raw) && raw is T typed)
        {
            value = typed;
            return this;
        }

        value = default!;
        _failures.Add($"Missing or invalid parameter {paramName}, " +
                      $"this means the tool has either did not go through the gating sequence " +
                      $"or that the parameter passed in the tool logic has a typo");
        return this;
    }

    public ToolParameterReader GetOptional<T>(string paramName, out T? value)
    {
        if (_values.TryGetValue(paramName, out object? raw) && raw is T typed)
        {
            value = typed;
            return this;
        }

        value = default;
        return this;
    }
}
