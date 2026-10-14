namespace Spondere.Abstractions.Ports;

// Typed output port handle. The CLR type T is the single source of truth for the
// wire type name. Call ToDescriptor() to produce the data-model PortDescriptor.
public sealed class OutputPort<T> where T : Types.IGraphType
{
    public string Name { get; }

    public OutputPort(string name)
    {
        Name = name;
    }

    public string TypeName => typeof(T).Name;

    public PortDescriptor ToDescriptor() => new(
        Name, TypeName, PortDirection.Output);
}