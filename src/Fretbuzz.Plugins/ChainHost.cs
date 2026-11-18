using Fretbuzz.Engine;
using Fretbuzz.Plugins.Native;

namespace Fretbuzz.Plugins;

/// <summary>
/// The host's side of the engine's effect chains. A chain as the user edits it (and presets store it) names plugins;
/// the engine only runs built-in effects, bridges and native instances. <see cref="Apply"/> turns one into the other:
/// C# plugin blocks get a bridge and an instance in this runtime (<see cref="Plugins"/>, ADR 0007), CLAP/VST3 blocks
/// an instance inside the engine (<see cref="Native"/>, ADR 0008). Control-thread API: one thread (the UI's).
/// </summary>
public sealed class ChainHost : IDisposable
{
    private readonly IEngine _engine;

    /// <param name="library">The C# plugins on offer; stays the caller's to dispose (after this host).</param>
    /// <param name="saveNativeState">Stores a native plugin's new state in its block: (input, block id, base64 state).</param>
    public ChainHost(IEngine engine, PluginLibrary library, NativePluginCatalog catalog, Action<int, string, string> saveNativeState)
    {
        _engine = engine;
        Plugins = new PluginHost(engine, library);
        Native = new NativeHost(engine, catalog, saveNativeState);
    }

    public PluginHost Plugins { get; }
    public NativeHost Native { get; }

    /// <summary>
    /// Installs <paramref name="chain"/> as an input's chain: instances of blocks that stay are kept (with their
    /// state and tails), those of blocks that left are freed. Returns what went wrong, block by block (a plugin that
    /// isn't installed, a file that doesn't load); everything else is installed regardless.
    /// </summary>
    public IReadOnlyList<string> Apply(int input, ChainSpec chain)
    {
        var errors = new List<string>();
        var engineChain = Plugins.Prepare(input, Native.Prepare(input, chain, errors), errors);
        if (_engine.SetChain(input, engineChain) is { } error) errors.Add(error);
        // Only now is the engine done with the instances the new chain dropped.
        Plugins.Release();
        Native.Release();
        return errors;
    }

    /// <summary>Whether a plugin block of an input's installed chain is running (its plugin was found and loaded).</summary>
    public bool IsRunning(int input, BlockSpec block) => block.Type switch
    {
        BlockTypes.Plugin => Plugins.Find(input, block.Id) is not null,
        BlockTypes.Native => Native.Find(input, block.Id) is not null,
        _ => false,
    };

    /// <summary>
    /// Every UI frame, with the engine's sample rate: hot reload, plugins re-prepared after a rate change, native
    /// plugins' main-thread work and state saving.
    /// </summary>
    public void Update(int sampleRate)
    {
        Plugins.Update(sampleRate);
        Native.Update(sampleRate);
    }

    /// <summary>Frees every instance. Stop the engine (or install empty chains) first.</summary>
    public void Dispose()
    {
        Native.Dispose();
        Plugins.Dispose();
    }
}
