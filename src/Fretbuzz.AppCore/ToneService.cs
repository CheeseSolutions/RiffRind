using Fretbuzz.Engine;
using Fretbuzz.Plugins;
using Fretbuzz.Plugins.Native;

namespace Fretbuzz.AppCore;

/// <summary>
/// The players' tones in the engine: each player's chain (<see cref="PlayerProfile.Tone"/>) installed on their input,
/// the plugins those chains use, and the presets. One thread (the UI's).
/// </summary>
public sealed class ToneService : IDisposable
{
    private readonly SettingsStore _settings;
    private readonly PluginLibrary _library;
    private volatile bool _pluginsChanged;

    public ToneService(IEngine engine, SettingsStore settings, PluginLibrary library, NativePluginCatalog catalog)
    {
        _settings = settings;
        _library = library;
        Chains = new ChainHost(engine, library, catalog, SaveNativeState);
        Presets = new PresetStore(settings.Paths.PresetsDirectory);
        Message = Presets.Refresh();
        // A plugin appeared or changed (on disk, or a scan found it): blocks that were waiting for it can be built now.
        library.Reloaded += OnLibraryReloaded;
        catalog.Scanned += () => _pluginsChanged = true; // raised on the scan thread
        settings.Changed += OnSettingsChanged;
    }

    public ChainHost Chains { get; }
    public PresetStore Presets { get; }

    /// <summary>What went wrong the last time a chain was installed or presets were read, or null.</summary>
    public string? Message { get; set; }

    private readonly ChainSpec?[] _songTones = new ChainSpec?[EngineAbi.MaxInputs];

    /// <summary>Installs every player's chain (start-up, after plugins changed). Inputs without a player get an empty one.</summary>
    public void ApplyAll()
    {
        for (var k = 0; k < EngineAbi.MaxInputs; k++)
            Install(k, _songTones[k] ?? (k < _settings.Players.Count ? _settings.Players[k].Tone : new ChainSpec()));
    }

    /// <summary>
    /// Plays <paramref name="chain"/> on a player's input for the song being played, without touching the player's
    /// own tone (ADR 0014); null goes back to the player's tone. The engine switches without a click.
    /// </summary>
    public void PlaySongTone(int player, ChainSpec? chain)
    {
        if ((uint)player >= (uint)_songTones.Length || ReferenceEquals(_songTones[player], chain)) return;
        _songTones[player] = chain;
        if ((uint)player < (uint)_settings.Players.Count) Install(player, chain ?? _settings.Players[player].Tone);
    }

    /// <summary>Whether a song's tone, not the player's own, is on the player's input.</summary>
    public bool HasSongTone(int player) => (uint)player < (uint)_songTones.Length && _songTones[player] is not null;

    /// <summary>
    /// Makes <paramref name="chain"/> a player's tone. <paramref name="rebuild"/>: blocks were added, removed, reordered
    /// or retargeted, so the engine's chain is rebuilt (unchanged blocks keep their state); false when the engine
    /// already has the change (a parameter or bypass sent to the running block).
    /// </summary>
    public void SetTone(int player, ChainSpec chain, bool rebuild)
    {
        if ((uint)player >= (uint)_settings.Players.Count) return;
        _settings.SetPlayer(player, _settings.Players[player] with { Tone = chain });
        if (rebuild)
        {
            Message = null;
            _songTones[player] = null; // the player edits their tone: that is what they want to hear
            Install(player, chain);
        }
    }

    private void Install(int input, ChainSpec chain)
    {
        var errors = Chains.Apply(input, chain);
        if (errors.Count > 0) Message = string.Join("; ", errors);
    }

    /// <summary>Every frame, with the engine's sample rate (see <see cref="ChainHost.Update"/>).</summary>
    public void Update(int sampleRate)
    {
        Chains.Update(sampleRate);
        if (!_pluginsChanged) return;
        _pluginsChanged = false;
        ApplyAll();
    }

    private void OnLibraryReloaded(IReadOnlyCollection<string> assemblies) => ApplyAll();

    private void OnSettingsChanged(MachineSettings previous)
    {
        // A player joined or left: their input's chain appears or goes.
        if (_settings.Machine.Inputs.Count != previous.Inputs.Count) ApplyAll();
    }

    /// <summary>A native plugin's state changed: store it in its block (the engine has it already).</summary>
    private void SaveNativeState(int input, string blockId, string state)
    {
        if (input >= _settings.Players.Count) return;
        var tone = _settings.Players[input].Tone;
        var i = tone.Blocks.FindIndex(b => b.Id == blockId && b.Type == BlockTypes.Native);
        if (i < 0 || tone.Blocks[i].State == state) return;
        var chain = Clone(tone);
        chain.Blocks[i] = chain.Blocks[i] with { State = state };
        SetTone(input, chain, rebuild: false);
    }

    /// <summary>A copy to edit: chains in settings and presets are never changed in place.</summary>
    public static ChainSpec Clone(ChainSpec chain) => new()
    {
        Blocks = [.. chain.Blocks.Select(b => b with { Params = new Dictionary<string, float>(b.Params) })],
    };

    /// <summary>Frees the plugin instances. Stop the engine first.</summary>
    public void Dispose()
    {
        _library.Reloaded -= OnLibraryReloaded;
        Chains.Dispose();
    }
}
