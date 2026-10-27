namespace Spondere.Core.Graphs;

/// <summary>A point an edge is routed through on the canvas.</summary>
/// <remarks>
/// A waypoint bends an edge so it can be drawn around nodes it would otherwise cross. It is presentation only:
/// no check reads it and the runtime never sees it, the same way a node's position is presentation.
/// </remarks>
public sealed record EdgeWaypoint
{
    /// <summary>The point's horizontal position on the canvas.</summary>
    public float X { get; }

    /// <summary>The point's vertical position on the canvas.</summary>
    public float Y { get; }

    /// <summary>Creates a waypoint.</summary>
    /// <param name="x">Horizontal position on the canvas.</param>
    /// <param name="y">Vertical position on the canvas.</param>
    public EdgeWaypoint(float x, float y)
    {
        X = x;
        Y = y;
    }
}
