using System.Numerics;
using Fretbuzz.Render;

namespace Fretbuzz.Views.Guitar;

/// <summary>
/// A hand's bones as its body is drawn from them (<see cref="Emit"/>): four fingers, the palm's bars, the heel, the
/// thumb and the forearm. The picking hand and the same hand tapping are each worked out as one, and blended while
/// the hand goes onto the neck and back (<see cref="Blend"/>), so that one hand changes its posture as it moves
/// instead of one fading into the other. Preallocated: nothing allocates per frame.
/// </summary>
internal sealed class HandFrame
{
    /// <summary>Each finger's knuckle, two joints and tip: finger f's at 4f to 4f + 3 (index to little finger).</summary>
    public readonly Vector3[] Joints = new Vector3[16];
    public readonly float[] Radius = new float[4];
    /// <summary>Which way each finger's nail faces (on its last bone's back).</summary>
    public readonly Vector3[] Nail = new Vector3[4];
    /// <summary>The palm: a bar per finger from the wrist's side (<see cref="Root"/>) to below its knuckle (<see cref="Base"/>).</summary>
    public readonly Vector3[] Root = new Vector3[4], Base = new Vector3[4];
    public float Palm, KnuckleOpacity = 1;
    /// <summary>The heel of the hand, on the little finger's side.</summary>
    public Vector3 HeelFrom, HeelTo;
    /// <summary>The thumb's joints (its first bone inside the hand), its radius, where it is webbed to the index's side and its nail.</summary>
    public readonly Vector3[] Thumb = new Vector3[4];
    public float ThumbRadius;
    public Vector3 Web, ThumbNail;
    /// <summary>The forearm, from the wrist, fading out toward its end.</summary>
    public Vector3 Wrist, ArmEnd;

    /// <summary>Finger <paramref name="f"/>'s joints, to be filled.</summary>
    public Span<Vector3> Finger(int f) => Joints.AsSpan(4 * f, 4);

    /// <summary>This frame becomes <paramref name="a"/> blended toward <paramref name="b"/> by <paramref name="t"/> (0: a).</summary>
    public void Blend(HandFrame a, HandFrame b, float t)
    {
        for (var k = 0; k < Joints.Length; k++) Joints[k] = Vector3.Lerp(a.Joints[k], b.Joints[k], t);
        for (var f = 0; f < 4; f++)
        {
            Radius[f] = float.Lerp(a.Radius[f], b.Radius[f], t);
            Nail[f] = Direction(a.Nail[f], b.Nail[f], t);
            Root[f] = Vector3.Lerp(a.Root[f], b.Root[f], t);
            Base[f] = Vector3.Lerp(a.Base[f], b.Base[f], t);
            Thumb[f] = Vector3.Lerp(a.Thumb[f], b.Thumb[f], t);
        }
        Palm = float.Lerp(a.Palm, b.Palm, t);
        KnuckleOpacity = float.Lerp(a.KnuckleOpacity, b.KnuckleOpacity, t);
        HeelFrom = Vector3.Lerp(a.HeelFrom, b.HeelFrom, t);
        HeelTo = Vector3.Lerp(a.HeelTo, b.HeelTo, t);
        ThumbRadius = float.Lerp(a.ThumbRadius, b.ThumbRadius, t);
        Web = Vector3.Lerp(a.Web, b.Web, t);
        ThumbNail = Direction(a.ThumbNail, b.ThumbNail, t);
        Wrist = Vector3.Lerp(a.Wrist, b.Wrist, t);
        ArmEnd = Vector3.Lerp(a.ArmEnd, b.ArmEnd, t);
    }

    private static Vector3 Direction(Vector3 a, Vector3 b, float t)
    {
        var d = Vector3.Lerp(a, b, t);
        return d.LengthSquared() > 1e-6f ? Vector3.Normalize(d) : a;
    }

    /// <summary>The body: fingers, palm, heel, thumb and forearm, with <paramref name="palmOpacity"/> for the solid parts.</summary>
    public void Emit(BodyBatch body, float palmOpacity)
    {
        for (var f = 0; f < 4; f++)
        {
            HighwayView.AddFinger(body, Joints.AsSpan(4 * f, 4), Radius[f], 1, KnuckleOpacity, Nail[f]);
            body.Add(Root[f], Palm * 1.15f, Base[f], Palm * 0.95f, palmOpacity, palmOpacity);
        }
        body.Add(HeelFrom, Palm * 1.3f, HeelTo, Palm, palmOpacity, palmOpacity);
        HighwayView.AddThumb(body, Thumb, ThumbRadius, Palm, Web, ThumbNail);
        body.Add(Wrist, Palm * 2f, ArmEnd, Palm * 2.1f, palmOpacity, 0);
    }
}
