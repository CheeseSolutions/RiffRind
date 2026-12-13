namespace RiffRind.Render;

/// <summary>
/// Where a borderless window (<see cref="GameWindow"/> with <c>framed: true</c>) can be moved by dragging, in window
/// units: the app's header band, minus what in it reacts to the pointer. The UI writes it every frame; the window
/// reads it when the pointer is pressed. Fixed-size, so a frame writes it without allocating.
/// </summary>
public sealed class FrameRegions
{
    public const int MaxHoles = 32;
    private readonly RectF[] _holes = new RectF[MaxHoles];

    /// <summary>The draggable band; empty for none.</summary>
    public RectF Drag { get; private set; }
    public int HoleCount { get; private set; }

    /// <summary>Starts this frame's regions: nothing draggable yet.</summary>
    public void Clear() { Drag = default; HoleCount = 0; }

    public void SetDrag(RectF band) => Drag = band;

    /// <summary>A part of the band that is a button or a field, not a handle (past <see cref="MaxHoles"/> it is ignored).</summary>
    public void AddHole(RectF rect)
    {
        if (HoleCount < MaxHoles) _holes[HoleCount++] = rect;
    }

    /// <summary>Whether a press at (<paramref name="x"/>, <paramref name="y"/>) starts moving the window.</summary>
    public bool Drags(float x, float y)
    {
        if (!Drag.Contains(x, y)) return false;
        for (var i = 0; i < HoleCount; i++)
        {
            if (_holes[i].Contains(x, y)) return false;
        }
        return true;
    }
}
