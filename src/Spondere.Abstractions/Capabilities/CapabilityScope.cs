namespace Spondere.Abstractions.Capabilities;

// Capability lifecycle scope. Built-in enum, not extensible by node authors.
// The capability designer picks the scope at design time.
// Application: one instance per process, registered at composition time (IInferenceDispatcher).
// Run: one instance per run, created by factory at run start (IRunControl).
// Node: one instance per node per run, created by factory at node start (IContentStream).
public enum CapabilityScope
{
    Application,

    Run,

    Node
}