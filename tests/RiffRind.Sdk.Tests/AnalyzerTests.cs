using System.Collections.Immutable;
using RiffRind.Sdk.Analyzers;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace RiffRind.Sdk.Tests;

public class AnalyzerTests
{
    /// <summary>Compiles <paramref name="body"/> as a plugin and returns the lines RR0001 flags (1-based within the source).</summary>
    private static async Task<int[]> Flagged(string source)
    {
        var refs = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Select(p => MetadataReference.CreateFromFile(p)).Append(MetadataReference.CreateFromFile(typeof(Effect).Assembly.Location));
        var compilation = CSharpCompilation.Create("Plugin", [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Preview))],
            refs, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var errors = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
        Assert.True(errors.Count == 0, string.Join("\n", errors));
        var diagnostics = await compilation.WithAnalyzers([new AudioThreadAllocationAnalyzer()]).GetAnalyzerDiagnosticsAsync();
        return [.. diagnostics.Where(d => d.Id == "RR0001").Select(d => d.Location.GetLineSpan().StartLinePosition.Line + 1).Order()];
    }

    private const string Header = """
        using System;
        using System.Linq;
        using System.Collections.Generic;
        using RiffRind.Sdk;
        """; // 4 lines

    [Fact]
    public async Task Flags_allocations_in_audio_thread_methods()
    {
        var lines = await Flagged(Header + """

            public sealed class Fx : Effect
            {
                private readonly float[] _buffer = new float[64];
                private int _count;
                public override EffectInfo Info { get; } = new("fx", "Fx", "Test", []);
                public override void Process(Span<float> left, Span<float> right)
                {
                    var a = new float[4];
                    var l = new List<int>();
                    var s = "n=" + _count;
                    var t = $"{_count}";
                    object o = _count;
                    var q = _buffer.Where(x => x > 0).Count();
                    Func<int> f = () => _count;
                    int[] c = [1, 2];
                    var u = _count.ToString();
                    Log(1, 2, 3);
                    Span<int> fine = [1, 2];
                    var ok = new Vec(1);
                    if (left.Length > 1 << 20) throw new InvalidOperationException("too long");
                    Span<float> stack = stackalloc float[8];
                }
                private static void Log(params int[] values) { }
                protected override void OnParamChanged(int index, float value) { var x = new object(); }
                public override void Reset() { Array.Clear(_buffer); }
                [AudioThread] private void Helper() { var b = new byte[1]; }
                private void NotChecked() { var b = new byte[1]; }
            }
            public readonly record struct Vec(float X);
            """);
        // 12 new float[], 13 new List, 14 concat (+ boxing of _count), 15 interpolation (the handler doesn't box),
        // 16 boxing, 17 LINQ Where + Count + lambda, 18 lambda, 19 collection expression, 20 ToString, 21 params array,
        // 28 OnParamChanged, 30 [AudioThread]. Not flagged: the Span collection expression, the struct, the throw,
        // stackalloc, and NotChecked.
        Assert.Equal([12, 13, 14, 14, 15, 16, 17, 17, 17, 18, 19, 20, 21, 28, 30], lines);
    }

    [Fact]
    public async Task Clean_effects_have_no_warnings()
    {
        var lines = await Flagged(Header + """

            public sealed class Gain : Effect
            {
                private Smoothed _gain;
                public override EffectInfo Info { get; } = new("gain", "Gain", "Utility", [new ParamInfo("db", "Gain", -24, 24, 0, "dB")]);
                protected override void OnPrepare() => _gain.Configure(SampleRate, 20, Db.ToGain(Param(0)));
                protected override void OnParamChanged(int index, float value) => _gain.SetTarget(Db.ToGain(value));
                public override void Process(Span<float> left, Span<float> right)
                {
                    for (var i = 0; i < left.Length; i++)
                    {
                        var g = _gain.Next();
                        left[i] *= g;
                        if (!right.IsEmpty) right[i] *= g;
                    }
                    Func<int, int> twice = static x => 2 * x;
                }
            }
            """);
        Assert.Empty(lines);
    }
}
