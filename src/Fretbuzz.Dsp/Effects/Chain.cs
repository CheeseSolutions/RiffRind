
namespace Fretbuzz.Dsp.Effects;

/// <summary>
/// A built chain: an immutable list of effect instances. Published to the audio thread by reference; editing a chain
/// means building a new one that keeps the instances of unchanged blocks (the engine's chain builder).
/// </summary>
public sealed unsafe class Chain
{
    private readonly Effect[] _blocks;

    public static readonly Chain Empty = new([]);

    private readonly string[] _ids;

    /// <param name="ids">Each block's stable id in its chain spec (what a rebuild matches instances by).</param>
    public Chain(Effect[] blocks, string[]? ids = null)
    {
        _blocks = blocks;
        _ids = ids ?? [];
    }

    public IReadOnlyList<Effect> Blocks => _blocks;

    /// <summary>Block <paramref name="index"/>'s id ("#index" when the chain was built without ids).</summary>
    public string IdOf(int index) => index < _ids.Length ? _ids[index] : $"#{index}";

    /// <summary>Whether the output is stereo (some block makes it so).</summary>
    public bool IsStereo => _blocks.Any(b => b.Info.MakesStereo);

    /// <summary>
    /// Runs the chain in place on <paramref name="left"/> (and <paramref name="right"/> once a block made the signal
    /// stereo). Returns whether <paramref name="right"/> holds a separate channel. Audio thread.
    /// </summary>
    public bool Process(float* left, float* right, int frames, float sampleRate, float* scratchL, float* scratchR)
    {
        var stereo = false;
        foreach (var block in _blocks)
        {
            if (block.SampleRate != sampleRate) block.SetSampleRate(sampleRate);
            if (!stereo && block.Info.MakesStereo)
            {
                Buffer.MemoryCopy(left, right, frames * sizeof(float), frames * sizeof(float));
                stereo = true;
            }
            block.Run(left, stereo ? right : null, frames, scratchL, scratchR);
        }
        return stereo;
    }
}
