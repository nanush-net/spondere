namespace Spondere.Abstractions.Ports;

// Typed input port handle. The CLR type T is the single source of truth for the
// wire type name. Call ToDescriptor() to produce the data-model PortDescriptor.
public sealed class InputPort<T> where T : Types.IGraphType
{
    public string Name { get; }
    public bool Required { get; }
    public ConvergenceSemantics Convergence { get; }
    public bool PersistContent { get; }

    public InputPort(string name, bool Required = true,
        ConvergenceSemantics Convergence = ConvergenceSemantics.And,
        bool PersistContent = false)
    {
        Name = name;
        this.Required = Required;
        this.Convergence = Convergence;
        this.PersistContent = PersistContent;
    }

    public string TypeName => typeof(T).Name;

    public PortDescriptor ToDescriptor() => new(
        Name, TypeName, PortDirection.Input, Convergence, PersistContent, Required);
}