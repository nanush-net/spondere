namespace Spondere.Client.UI.Layout;

// Stream lifecycle status. Drives the roster stream dot color
// and the viewport header status block.
public enum StreamStatus
{
    Idle,
    Running,
    Hitl,
    Error,
    Done
}