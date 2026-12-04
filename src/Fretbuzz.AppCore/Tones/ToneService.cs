using Fretbuzz.Audio.Engine;
using Fretbuzz.Plugins;
using Fretbuzz.Plugins.Native;

namespace Fretbuzz.AppCore;

/// <summary>
/// The tones in the engine: on every seat's input the chain of the tone that seat plays now, the plugins those
/// chains use, and the tone library. A seat plays, first match: the tone being tried in the Studio
/// (<see cref="Audition"/>), the tone of the song being played (<see cref="PlaySongTone"/>), its gear's tone, the
/// machine's default tone. One thread (the UI's).
/// </summary>
public sealed class ToneService : IDisposable
{
    private readonly SettingsStore _settings;
    private readonly PluginLibrary _plugins;
    private readonly Wanted?[] _songTones = new Wanted?[EngineAbi.MaxInputs];
    private readonly string[] _playing = new string[EngineAbi.MaxInputs];
    private readonly ChainSpec?[] _installed = new ChainSpec?[EngineAbi.MaxInputs];
    private static readonly ChainSpec Empty = new();
    private Wanted? _audition;

    /// <summary>A tone to play: of the library by name, or (<paramref name="Chain"/> given) a chain that isn't in it, like a chart's own tone.</summary>
    private sealed record Wanted(string Name, ChainSpec? Chain)
    {
        public bool Is(string? name, ChainSpec? chain) => name == Name && ReferenceEquals(chain, Chain);
    }
    private volatile bool _pluginsChanged;

    public ToneService(IEngine engine, SettingsStore settings, PluginLibrary plugins, NativePluginCatalog catalog)
    {
        _settings = settings;
        _plugins = plugins;
        Array.Fill(_playing, "");
        Chains = new ChainHost(engine, plugins, catalog, SaveNativeState);
        Library = new ToneLibrary(settings.Paths.TonesDirectory);
        Problem = Library.Refresh();
        // A plugin appeared or changed (on disk, or a scan found it): blocks that were waiting for it can be built now.
        plugins.Reloaded += OnLibraryReloaded;
        catalog.Scanned += () => _pluginsChanged = true; // raised on the scan thread
        settings.Changed += _ => Apply(force: false);
    }

    /// <summary>The chains as installed, with their plugins. Inside AppCore only: screens edit through <see cref="ToneEditor"/>.</summary>
    internal ChainHost Chains { get; }
    /// <summary>The CLAP/VST3 plugins' latest log lines.</summary>
    public IReadOnlyList<string> NativeLog => Chains.Native.Log;
    public ToneLibrary Library { get; }

    /// <summary>What went wrong the last time a chain was installed, a plugin asked for or tones read or written, or null.</summary>
    public Problem? Problem
    {
        get => _problem ?? Library.Problem;
        internal set => _problem = value;
    }
    private Problem? _problem;

    /// <summary>The name of the tone on a seat's input ("" for a seat that isn't taken).</summary>
    public string Playing(int seat) => (uint)seat < (uint)_playing.Length ? _playing[seat] : "";

    /// <summary>The tone a gear plays outside songs: its own, else the machine's default.</summary>
    public string ToneOf(Gear gear) => gear.Tone.Length > 0 && Library.Find(gear.Tone) is not null ? gear.Tone : _settings.Machine.DefaultTone;

    private Wanted WantedOn(int seat)
    {
        if (seat >= _settings.Roster.Seats.Count) return new Wanted("", null);
        return _audition ?? _songTones[seat] ?? new Wanted(ToneOf(_settings.Roster.Seats[seat].Gear), null);
    }

    /// <summary>Installs every seat's chain (start-up, after plugins changed). Inputs without a seat get an empty one.</summary>
    public void ApplyAll() => Apply(force: true);

    private void Apply(bool force)
    {
        for (var k = 0; k < EngineAbi.MaxInputs; k++)
        {
            var wanted = WantedOn(k);
            var name = wanted.Name;
            var chain = wanted.Chain ?? (name.Length == 0 ? Empty : Library.Find(name)?.Chain ?? Empty);
            if (!force && ReferenceEquals(chain, _installed[k]) && name == _playing[k]) continue;
            _playing[k] = name;
            Install(k, chain);
        }
    }

    /// <summary>
    /// Plays the tone called <paramref name="tone"/> on a seat's input for the song being played, without touching
    /// the gear's own tone (ADR 0014); null goes back to that. With <paramref name="chain"/> it is that chain under
    /// the name, not a tone of the library (the chart's own tone). The engine switches without a click.
    /// </summary>
    public void PlaySongTone(int seat, string? tone, ChainSpec? chain = null)
    {
        if ((uint)seat >= (uint)_songTones.Length) return;
        if (_songTones[seat] is { } now ? now.Is(tone, chain) : tone is null) return;
        _songTones[seat] = tone is null ? null : new Wanted(tone, chain);
        Apply(force: false);
    }

    /// <summary>Whether a song's tone, not the gear's own, is on the seat's input.</summary>
    public bool HasSongTone(int seat) => (uint)seat < (uint)_songTones.Length && _songTones[seat] is not null;

    /// <summary>
    /// Plays a tone on every seat while it is tried or edited in the Studio; null ends that. With
    /// <paramref name="chain"/> it is that chain under the name, not a tone of the library.
    /// </summary>
    public void Audition(string? tone, ChainSpec? chain = null)
    {
        if (_audition is { } now ? now.Is(tone, chain) : tone is null) return;
        _audition = tone is null ? null : new Wanted(tone, chain);
        Problem = null;
        Apply(force: false);
    }

    /// <summary>
    /// Stores an edited tone in the library. <paramref name="rebuild"/>: blocks were added, removed, reordered or
    /// retargeted, so the chains of the inputs playing it are rebuilt (unchanged blocks keep their state); false
    /// when the engine already has the change (a parameter or bypass sent to the running blocks).
    /// </summary>
    public void Store(Tone tone, bool rebuild)
    {
        Library.Set(tone);
        if (rebuild) Problem = null;
        for (var k = 0; k < EngineAbi.MaxInputs; k++)
        {
            if (!string.Equals(_playing[k], tone.Name, StringComparison.OrdinalIgnoreCase)) continue;
            if (WantedOn(k).Chain is not null) continue; // a chain of that name that isn't the library's
            if (rebuild) Install(k, tone.Chain);
            else _installed[k] = tone.Chain; // the engine has it already
        }
    }

    /// <summary>The tone list changed: inputs that played a tone that is gone fall back.</summary>
    public void Refresh() => Apply(force: false);

    /// <summary>
    /// Renames a tone of the library (a built-in one gets an own copy under the new name). It keeps its users: the gears
    /// playing it, the default (unless a built-in one was renamed: that stays), the songs' tones mapped to it. False
    /// when the name is empty or taken.
    /// </summary>
    public bool Rename(string from, string to)
    {
        to = to.Trim();
        var factory = ToneLibrary.IsFactory(from);
        if (!Library.Rename(from, to)) return false;
        bool Is(string name) => string.Equals(name, from, StringComparison.OrdinalIgnoreCase);
        var machine = _settings.Machine;
        _settings.Set(machine with
        {
            DefaultTone = Is(machine.DefaultTone) && !factory ? to : machine.DefaultTone,
            Gears = [.. machine.Gears.Select(g => Is(g.Tone) ? g with { Tone = to } : g)],
            SongParts = machine.SongParts.ToDictionary(e => e.Key, e => e.Value with
            {
                Tones = e.Value.Tones.ToDictionary(t => t.Key, t => t.Value.Kind == ToneChoiceKind.Library && Is(t.Value.Name) ? t.Value with { Name = to } : t.Value),
            }),
        });
        Refresh();
        return true;
    }

    /// <summary>Deletes an own tone (an edited built-in one is back as built); seats that played it fall back.</summary>
    public void Delete(string name)
    {
        if (Library.Delete(name)) Refresh();
    }

    private void Install(int input, ChainSpec chain)
    {
        _installed[input] = chain;
        var errors = Chains.Apply(input, chain);
        if (errors.Count > 0) Problem = new Problem(ProblemKind.ChainIncomplete, string.Join("; ", errors));
    }

    /// <summary>Every frame, with the engine's sample rate (see <see cref="ChainHost.Update"/>).</summary>
    public void Update(int sampleRate)
    {
        Chains.Update(sampleRate);
        Library.SaveIfDue();
        if (!_pluginsChanged) return;
        _pluginsChanged = false;
        ApplyAll();
    }

    private void OnLibraryReloaded(IReadOnlyCollection<string> assemblies) => ApplyAll();

    /// <summary>A native plugin's state changed: store it in its block (the engine has it already).</summary>
    private void SaveNativeState(int input, string blockId, string state)
    {
        if ((uint)input >= (uint)_playing.Length || Library.Find(_playing[input]) is not { } tone) return;
        var i = tone.Chain.Blocks.FindIndex(b => b.Id == blockId && b.Type == BlockTypes.Native);
        if (i < 0 || tone.Chain.Blocks[i].State == state) return;
        var chain = Clone(tone.Chain);
        chain.Blocks[i] = chain.Blocks[i] with { State = state };
        Store(tone with { Chain = chain }, rebuild: false);
    }

    /// <summary>A copy to edit: chains in the library are never changed in place.</summary>
    public static ChainSpec Clone(ChainSpec chain) => new()
    {
        Blocks = [.. chain.Blocks.Select(b => b with { Params = new Dictionary<string, float>(b.Params) })],
    };

    /// <summary>Frees the plugin instances. Stop the engine first.</summary>
    public void Dispose()
    {
        Library.Flush();
        _plugins.Reloaded -= OnLibraryReloaded;
        Chains.Dispose();
    }
}
