using Fretbuzz.Dsp.Effects;

namespace Fretbuzz.Audio.Engine.Core;

/// <summary>
/// Stands in, silently passing the signal on, for a block the engine can't build: an unknown type, a plugin that
/// isn't installed or didn't start. It keeps a chain's blocks at the positions the spec gives them, so the host
/// addresses a block by its index in the spec (<see cref="IEngine.SetBlockParam"/>) whatever is missing.
/// </summary>
public sealed class MissingBlock(string type) : Effect(new EffectInfo(type, "Missing", "", []))
{
    public override void Reset() { }

    protected override void Process(Span<float> left, Span<float> right) { }
}
