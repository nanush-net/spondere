namespace Spondere.Client.UI.Layout;

// The three viewport context types (D-UI-002).
// Stream: running session (projections, canvas, stream config)
// InstanceSettings: base config (static graph, profile, edit archetype)
// Standalone: top-level, not tied to runtime (archetype, admin, catalog)
public enum ViewportContext
{
    Stream,
    InstanceSettings,
    Standalone
}