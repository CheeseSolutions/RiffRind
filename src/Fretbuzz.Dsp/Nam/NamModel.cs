
namespace Fretbuzz.Dsp.Nam;

/// <summary>A layer's activation: Tanh, ReLU, Hardtanh, Sigmoid or LeakyReLU (with its slope).</summary>
public readonly record struct NamActivation(string Type, float NegativeSlope = 0.01f);

/// <summary>
/// One layer array of a NAM WaveNet. A1 (.nam 0.5): one kernel size and activation for all layers, a 1×1 head.
/// A2 (.nam 0.6+): per-layer kernel sizes and activations, a causal convolution as the head, optional layer 1×1.
/// </summary>
public sealed record NamLayerArray(
    int InputSize, int ConditionSize, int HeadSize, int Channels, int[] KernelSizes, int[] Dilations,
    NamActivation[] Activations, bool HeadBias, int HeadKernel = 1, int HeadDilation = 1, bool Layer1x1 = true);

/// <summary>
/// A Neural Amp Modeler WaveNet: its layer arrays, a flat weight list and metadata (see Fretbuzz.Formats.Nam for
/// reading .nam files). Supports WaveNet A1 and A2 (non-gated, no FiLM, no grouped convolutions, no head1x1).
/// </summary>
public sealed class NamModel
{
    public required string Version { get; init; }
    public required string Architecture { get; init; }
    public required IReadOnlyList<NamLayerArray> LayerArrays { get; init; }
    public required float[] Weights { get; init; }
    /// <summary>The rate the model was trained at; it must run at that rate (resample otherwise).</summary>
    public double SampleRate { get; init; } = 48000;
    /// <summary>Output loudness in dB (metadata "loudness"), for level normalization. Null if absent.</summary>
    public double? Loudness { get; init; }
    /// <summary>The reamp interface's level in dBu that corresponds to 0 dBFS at the input (calibration), if known.</summary>
    public double? InputLevelDbu { get; init; }
    public double? OutputLevelDbu { get; init; }
    public string? Name { get; init; }
}
