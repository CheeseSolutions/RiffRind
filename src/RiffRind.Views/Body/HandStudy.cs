using System.Numerics;
using RiffRind.Body;
using RiffRind.Render;

namespace RiffRind.Views.Body;

/// <summary>
/// A hand by itself, in a few postures from a few sides: for looking at the hands' shape and joints without an
/// instrument in the way (tools/RiffRind.Shots --only anatomy). The same skeleton and skin every view draws
/// (<see cref="HandAnatomy"/>, <see cref="HandBody"/>).
/// </summary>
public sealed class HandStudy(Renderer renderer) : IDisposable
{
    private readonly BodyBatch _body = new(renderer);
    private readonly Vector3[] _joints = new Vector3[HandAnatomy.Joints];

    public static IReadOnlyList<string> Postures { get; } = ["rest", "flat", "spread", "fist", "point", "press", "pinch", "cup"];
    public static IReadOnlyList<string> Sides { get; } = ["palm", "back", "thumb", "little", "tips"];

    /// <summary>Draws a right hand of <paramref name="size"/> average hands in <paramref name="posture"/> seen from
    /// <paramref name="side"/>, <paramref name="stretch"/> times as wide across (as a hand over wide frets is drawn).</summary>
    public void Draw(RenderTarget target, int width, int height, string posture, string side, float size = 1, float stretch = 1)
    {
        var hand = size == 1 ? HandAnatomy.Medium : new HandAnatomy(size);
        // Millimetres as units: the fingers point up, the palm faces the viewer.
        var frame = new PalmFrame(new Vector3(0, -70, 0), Vector3.UnitY, -Vector3.UnitX, Vector3.UnitZ, 1);
        var pose = Posture(hand, frame, posture);
        hand.Place(frame, pose, _joints);
        _body.Clear();
        HandBody.Emit(_body, hand, frame, _joints, HandAnatomy.ThumbToward(frame, pose.Thumb), new(2.5f, 2.1f, 1, true, frame.Wrist - frame.Forward * 90));
        _body.Stretch(0, stretch);
        var eye = side switch
        {
            "back" => new Vector3(0, 20, -430),
            "thumb" => new Vector3(430, 20, 60),
            "little" => new Vector3(-430, 20, 60),
            "tips" => new Vector3(0, 400, 200),
            _ => new Vector3(0, 20, 430),
        };
        const float fov = MathF.PI * 34 / 180;
        var viewProj = Matrix4x4.CreateLookAt(eye, new Vector3(0, 5, 0), side == "tips" ? -Vector3.UnitZ : Vector3.UnitY)
            * Matrix4x4.CreatePerspectiveFieldOfView(fov, (float)width / Math.Max(1, height), 10f, 2000f);
        target.Begin(width, height, ViewPalette.Stage.Background);
        // (No fog: it starts far behind the hand.)
        _body.Draw(new Scene(viewProj, eye, LaneScene.Light, 5000, 6000, default, new Vector2(width, height), new Vector2(0.5f, 0.5f)), ViewPalette.Stage.Hand, Blend, height, fov, within: Within, trunk: Trunk);
        target.End();
    }

    /// <summary>How far apart a finger's surface and the palm's melt together (millimetres), a finger's own bones (a
    /// share of that) and the palm's parts.</summary>
    internal const float Blend = 5f, Within = 0.45f, Trunk = 1.3f;

    private static HandPosture Posture(HandAnatomy hand, in PalmFrame frame, string name)
    {
        var pose = HandAnatomy.Rest;
        Span<float> busy = [1, 0, 0, 0];
        switch (name)
        {
            case "flat":
                for (var f = 0; f < 4; f++) pose[f] = default;
                pose.Thumb = new() { Radial = 0.5f, Palmar = 0.1f };
                pose.Cup = 0;
                break;
            case "spread":
                for (var f = 0; f < 4; f++) pose[f] = new() { Spread = hand.Bones(f).Spread * (f < 2 ? -1 : 1) * (f is 1 or 2 ? 0.5f : 1) };
                pose.Thumb = new() { Radial = 1.0f, Palmar = 0.15f };
                pose.Cup = 0;
                break;
            case "fist":
                for (var f = 0; f < 4; f++) pose[f] = new() { Knuckle = 1.5f, Middle = 1.85f, End = 1.2f };
                pose.Thumb = new() { Radial = 0.1f, Palmar = 0.8f, Knuckle = 0.6f, End = 0.9f };
                pose.Cup = 1;
                break;
            case "point":
                // The index straight, the others as they follow it.
                pose.Index = default;
                for (var f = 1; f < 4; f++) pose[f] = HandSolver.Follow(pose, f, busy);
                break;
            case "press":
                // The index pressing on something in front of the palm, arched onto its tip; the others follow.
                HandSolver.Touch(hand, 0, hand.Axes(frame, 0, pose.Cup), 1, frame.At(new Vector3(-32, 135, 42) * hand.Size), out pose.Index, frame.Volar, 1);
                for (var f = 1; f < 4; f++) pose[f] = HandSolver.Follow(pose, f, busy);
                break;
            case "pinch":
                {
                    var at = frame.At(new Vector3(-34, 118, 50) * hand.Size);
                    HandSolver.Touch(hand, 0, hand.Axes(frame, 0, pose.Cup), 1, at, out pose.Index);
                    HandSolver.Oppose(hand, frame, at + frame.Volar * 6 - frame.Forward * 10, out pose.Thumb);
                    for (var f = 1; f < 4; f++) pose[f] = HandSolver.Follow(pose, f, busy);
                    break;
                }
            case "cup":
                pose.Cup = 1;
                break;
        }
        return pose;
    }

    public void Dispose() => _body.Dispose();
}
