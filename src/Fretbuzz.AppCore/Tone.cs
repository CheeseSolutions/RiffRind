using System.Text.Json;
using System.Text.Json.Serialization;
using Fretbuzz.Analysis.Detection;
using Fretbuzz.Engine;
using Fretbuzz.Game;
using Fretbuzz.Music;

namespace Fretbuzz.AppCore;

/// <summary>A named chain of the tone library, stored as JSON in the tones directory (or built in).</summary>
public sealed record Tone(string Name, ChainSpec Chain)
{
    /// <summary>Hand-edited files: no null blocks, ids or parameters.</summary>
    internal static ChainSpec Sanitize(ChainSpec? chain) => new()
    {
        Blocks = [.. (chain?.Blocks ?? []).Where(b => b is not null && b.Type is not null)
            .Select(b => b with { Id = b.Id ?? "", Params = b.Params ?? [] })],
    };
}
